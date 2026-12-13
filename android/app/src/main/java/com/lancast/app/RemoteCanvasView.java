package com.lancast.app;

import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Rect;
import android.graphics.RectF;
import android.os.Build;
import android.os.Handler;
import android.os.Looper;
import android.os.Vibrator;
import android.view.MotionEvent;
import android.view.SurfaceHolder;
import android.view.SurfaceView;
import java.util.List;
import java.util.concurrent.ConcurrentLinkedQueue;

public class RemoteCanvasView extends SurfaceView implements SurfaceHolder.Callback {
    public interface InputListener {
        void onMouseMove(float nx, float ny);
        void onMouseEvent(byte action, byte btn, float nx, float ny, int delta);
        void onZoomChanged(float zoom);
    }

    private static class FrameWork {
        boolean isDelta;
        byte[] fullJpeg;
        int screenW;
        int screenH;
        List<Protocol.VideoTile> tiles;
    }

    private final InputListener inputListener;
    private final ConcurrentLinkedQueue<FrameWork> workQueue = new ConcurrentLinkedQueue<>();
    private final Object decodeWake = new Object();
    private final Object renderLock = new Object();
    private final Paint drawPaint = new Paint(Paint.FILTER_BITMAP_FLAG | Paint.DITHER_FLAG);
    private final Paint bgPaint = new Paint();
    private final Paint textPaint = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Handler mainHandler = new Handler(Looper.getMainLooper());

    private volatile boolean surfaceReady;
    private volatile boolean running = true;
    private Thread decodeThread;
    private Bitmap screenBitmap;
    private Canvas screenCanvas;

    // View & transform state
    private final RectF baseDrawRect = new RectF();
    private final RectF transformedRect = new RectF();
    private float zoom = 1.0f;
    private float panX = 0f;
    private float panY = 0f;

    // Touch & pointer state
    private boolean trackpadMode = true;
    private boolean canControl = false;
    private float sensitivity = 1.4f;
    private float curX = 0.5f;
    private float curY = 0.5f;

    private int touchCount;
    private long touchStartTime;
    private float startX, startY, lastX, lastY, totalMoved;
    private long lastTapTime;
    private boolean isDraggingLeft;
    private boolean longPressFired;
    private float pinchStartDist, pinchStartZoom;
    private float twoStartMidX, twoStartMidY, twoLastMidX, twoLastMidY;
    private float twoStartPanX, twoStartPanY, twoMoved, twoScrollAccum;
    private boolean twoIsPinch;

    private final Runnable longPressRunnable = new Runnable() {
        @Override
        public void run() {
            if (!trackpadMode && touchCount == 1 && totalMoved < 24f && canControl) {
                longPressFired = true;
                vibrate(25);
                if (inputListener != null) {
                    inputListener.onMouseEvent(Protocol.MOUSE_DOWN, Protocol.BTN_RIGHT, curX, curY, 0);
                    inputListener.onMouseEvent(Protocol.MOUSE_UP, Protocol.BTN_RIGHT, curX, curY, 0);
                }
            }
        }
    };

    public RemoteCanvasView(Context context, InputListener listener) {
        super(context);
        this.inputListener = listener;
        getHolder().addCallback(this);
        setFocusable(true);
        setFocusableInTouchMode(true);

        bgPaint.setColor(Color.rgb(4, 8, 18));
        textPaint.setColor(Color.rgb(148, 163, 184));
        textPaint.setTextAlign(Paint.Align.CENTER);
        textPaint.setTextSize(38f);

        decodeThread = new Thread(this::decodeLoop, "LanCast-ApkDecode");
        decodeThread.setDaemon(true);
        decodeThread.start();
    }

    public void setCanControl(boolean canControl) { this.canControl = canControl; }
    public void setTrackpadMode(boolean trackpadMode) { this.trackpadMode = trackpadMode; }
    public boolean isTrackpadMode() { return trackpadMode; }
    public void setSensitivity(float sens) { this.sensitivity = sens; }
    public float getCurX() { return curX; }
    public float getCurY() { return curY; }
    public float getZoom() { return zoom; }

    public void setZoom(float z) {
        this.zoom = Math.max(1.0f, Math.min(4.0f, z));
        if (this.zoom <= 1.02f) {
            this.zoom = 1.0f;
            this.panX = 0f;
            this.panY = 0f;
        }
        clampPan();
        renderCurrentFrame();
        if (inputListener != null) inputListener.onZoomChanged(this.zoom);
    }

    public void resetZoom() {
        setZoom(1.0f);
    }

    public void submitJpegFrame(byte[] jpegBytes) {
        // Full frame supersedes any older queued frames cleanly
        workQueue.clear();
        FrameWork fw = new FrameWork();
        fw.isDelta = false;
        fw.fullJpeg = jpegBytes;
        workQueue.add(fw);
        synchronized (decodeWake) {
            decodeWake.notify();
        }
    }

    public void submitDeltaTiles(int w, int h, List<Protocol.VideoTile> tiles) {
        FrameWork fw = new FrameWork();
        fw.isDelta = true;
        fw.screenW = w;
        fw.screenH = h;
        fw.tiles = tiles;
        workQueue.add(fw);
        synchronized (decodeWake) {
            decodeWake.notify();
        }
    }

    public void release() {
        running = false;
        mainHandler.removeCallbacks(longPressRunnable);
        workQueue.clear();
        synchronized (decodeWake) {
            decodeWake.notifyAll();
        }
        synchronized (renderLock) {
            screenCanvas = null;
            if (screenBitmap != null) {
                screenBitmap.recycle();
                screenBitmap = null;
            }
        }
    }

    private void decodeLoop() {
        BitmapFactory.Options opts = new BitmapFactory.Options();
        // Full 32-bit ARGB_8888 for crisp ClearType text and zero color banding
        opts.inPreferredConfig = Bitmap.Config.ARGB_8888;
        Paint tilePaint = new Paint();

        while (running) {
            FrameWork fw = workQueue.poll();
            if (fw == null) {
                synchronized (decodeWake) {
                    if (workQueue.isEmpty() && running) {
                        try { decodeWake.wait(100); } catch (InterruptedException e) { break; }
                    }
                }
                continue;
            }

            try {
                if (!fw.isDelta && fw.fullJpeg != null) {
                    Bitmap decoded = BitmapFactory.decodeByteArray(fw.fullJpeg, 0, fw.fullJpeg.length, opts);
                    if (decoded != null) {
                        synchronized (renderLock) {
                            if (screenBitmap == null || screenBitmap.isRecycled() ||
                                screenBitmap.getWidth() != decoded.getWidth() ||
                                screenBitmap.getHeight() != decoded.getHeight()) {
                                if (screenBitmap != null) screenBitmap.recycle();
                                screenBitmap = Bitmap.createBitmap(decoded.getWidth(), decoded.getHeight(), Bitmap.Config.ARGB_8888);
                                screenCanvas = new Canvas(screenBitmap);
                            }
                            screenCanvas.drawBitmap(decoded, 0, 0, tilePaint);
                        }
                        decoded.recycle();
                    }
                } else if (fw.isDelta && fw.tiles != null) {
                    synchronized (renderLock) {
                        if (screenBitmap == null || screenBitmap.isRecycled() ||
                            screenBitmap.getWidth() != fw.screenW ||
                            screenBitmap.getHeight() != fw.screenH) {
                            if (screenBitmap != null) screenBitmap.recycle();
                            screenBitmap = Bitmap.createBitmap(Math.max(1, fw.screenW), Math.max(1, fw.screenH), Bitmap.Config.ARGB_8888);
                            screenCanvas = new Canvas(screenBitmap);
                        }
                        for (int i = 0; i < fw.tiles.size(); i++) {
                            Protocol.VideoTile tile = fw.tiles.get(i);
                            Bitmap tb = BitmapFactory.decodeByteArray(tile.jpegBytes, 0, tile.jpegBytes.length, opts);
                            if (tb != null) {
                                screenCanvas.drawBitmap(tb, tile.x, tile.y, tilePaint);
                                tb.recycle();
                            }
                        }
                    }
                }

                // Batch multiple queued delta frames before posting to SurfaceView to stay ultra-responsive
                if (workQueue.isEmpty()) {
                    renderCurrentFrame();
                }
            } catch (Throwable ignored) {
            }
        }
    }

    private void renderCurrentFrame() {
        if (!surfaceReady) return;
        SurfaceHolder holder = getHolder();
        Canvas c = null;
        try {
            // GPU-accelerated hardware canvas on Android 8+ (API 26+): <1ms blit + crisp GPU bilinear filtering!
            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                try {
                    c = holder.lockHardwareCanvas();
                } catch (Throwable ignored) {
                    c = null;
                }
            }
            if (c == null) {
                c = holder.lockCanvas();
            }
            if (c == null) return;

            int vw = c.getWidth();
            int vh = c.getHeight();
            c.drawRect(0, 0, vw, vh, bgPaint);

            synchronized (renderLock) {
                if (screenBitmap == null || screenBitmap.isRecycled()) {
                    c.drawText("正在等待电脑画面...", vw / 2f, vh / 2f, textPaint);
                    return;
                }

                int bw = screenBitmap.getWidth();
                int bh = screenBitmap.getHeight();
                float imgAspect = (float) bw / Math.max(1, bh);
                float viewAspect = (float) vw / Math.max(1, vh);

                float drawW, drawH;
                if (viewAspect > imgAspect) {
                    drawH = vh;
                    drawW = drawH * imgAspect;
                } else {
                    drawW = vw;
                    drawH = drawW / imgAspect;
                }
                float left = (vw - drawW) / 2f;
                float top = (vh - drawH) / 2f;
                baseDrawRect.set(left, top, left + drawW, top + drawH);

                clampPan();
                float cx = vw / 2f;
                float cy = vh / 2f;
                float scaledW = drawW * zoom;
                float scaledH = drawH * zoom;
                float tLeft = cx - scaledW / 2f + panX;
                float tTop = cy - scaledH / 2f + panY;
                transformedRect.set(tLeft, tTop, tLeft + scaledW, tTop + scaledH);

                Rect src = new Rect(0, 0, bw, bh);
                c.drawBitmap(screenBitmap, src, transformedRect, drawPaint);
            }
        } catch (Throwable ignored) {
        } finally {
            if (c != null) {
                try { holder.unlockCanvasAndPost(c); } catch (Throwable ignored) {}
            }
        }
    }

    private void clampPan() {
        if (zoom <= 1.02f) {
            panX = 0f;
            panY = 0f;
            return;
        }
        float maxX = Math.max(0f, (baseDrawRect.width() * zoom - getWidth()) / 2f + 60f);
        float maxY = Math.max(0f, (baseDrawRect.height() * zoom - getHeight()) / 2f + 60f);
        panX = Math.max(-maxX, Math.min(maxX, panX));
        panY = Math.max(-maxY, Math.min(maxY, panY));
    }

    private float mapScreenToNormX(float sx) {
        float w = transformedRect.width();
        if (w <= 1f) return 0.5f;
        float nx = (sx - transformedRect.left) / w;
        return Math.max(0f, Math.min(1f, nx));
    }

    private float mapScreenToNormY(float sy) {
        float h = transformedRect.height();
        if (h <= 1f) return 0.5f;
        float ny = (sy - transformedRect.top) / h;
        return Math.max(0f, Math.min(1f, ny));
    }

    @Override
    public boolean onTouchEvent(MotionEvent ev) {
        int action = ev.getActionMasked();
        int ptrCount = ev.getPointerCount();

        switch (action) {
            case MotionEvent.ACTION_DOWN: {
                mainHandler.removeCallbacks(longPressRunnable);
                longPressFired = false;
                touchCount = 1;
                long now = System.currentTimeMillis();
                touchStartTime = now;
                startX = lastX = ev.getX();
                startY = lastY = ev.getY();
                totalMoved = 0f;

                if (trackpadMode) {
                    if (now - lastTapTime < 280 && canControl) {
                        isDraggingLeft = true;
                        vibrate(15);
                        if (inputListener != null) {
                            inputListener.onMouseEvent(Protocol.MOUSE_DOWN, Protocol.BTN_LEFT, curX, curY, 0);
                        }
                    }
                } else if (canControl) {
                    curX = mapScreenToNormX(startX);
                    curY = mapScreenToNormY(startY);
                    if (inputListener != null) inputListener.onMouseMove(curX, curY);
                    mainHandler.postDelayed(longPressRunnable, 460);
                }
                return true;
            }

            case MotionEvent.ACTION_POINTER_DOWN: {
                mainHandler.removeCallbacks(longPressRunnable);
                if (ptrCount == 2) {
                    if (isDraggingLeft && inputListener != null) {
                        inputListener.onMouseEvent(Protocol.MOUSE_UP, Protocol.BTN_LEFT, curX, curY, 0);
                        isDraggingLeft = false;
                    }
                    touchCount = 2;
                    touchStartTime = System.currentTimeMillis();
                    float x0 = ev.getX(0), y0 = ev.getY(0);
                    float x1 = ev.getX(1), y1 = ev.getY(1);
                    pinchStartDist = Math.max(15f, (float) Math.hypot(x1 - x0, y1 - y0));
                    pinchStartZoom = zoom;
                    twoStartMidX = twoLastMidX = (x0 + x1) / 2f;
                    twoStartMidY = twoLastMidY = (y0 + y1) / 2f;
                    twoStartPanX = panX;
                    twoStartPanY = panY;
                    twoMoved = 0f;
                    twoScrollAccum = 0f;
                    twoIsPinch = false;
                }
                return true;
            }

            case MotionEvent.ACTION_MOVE: {
                if (touchCount == 1 && ptrCount == 1) {
                    float x = ev.getX();
                    float y = ev.getY();
                    float dx = x - lastX;
                    float dy = y - lastY;
                    lastX = x;
                    lastY = y;
                    totalMoved += Math.abs(dx) + Math.abs(dy);
                    if (totalMoved > 24f) mainHandler.removeCallbacks(longPressRunnable);

                    if (!canControl) return true;

                    if (trackpadMode) {
                        float refW = Math.max(400f, baseDrawRect.width());
                        float refH = Math.max(240f, baseDrawRect.height());
                        curX = Math.max(0f, Math.min(1f, curX + (dx * sensitivity) / refW));
                        curY = Math.max(0f, Math.min(1f, curY + (dy * sensitivity) / refH));
                        if (inputListener != null) inputListener.onMouseMove(curX, curY);
                    } else if (!longPressFired) {
                        if (!isDraggingLeft && totalMoved > 18f) {
                            isDraggingLeft = true;
                            float nx0 = mapScreenToNormX(startX);
                            float ny0 = mapScreenToNormY(startY);
                            if (inputListener != null) {
                                inputListener.onMouseEvent(Protocol.MOUSE_DOWN, Protocol.BTN_LEFT, nx0, ny0, 0);
                            }
                        }
                        curX = mapScreenToNormX(x);
                        curY = mapScreenToNormY(y);
                        if (inputListener != null) inputListener.onMouseMove(curX, curY);
                    }
                } else if (touchCount == 2 && ptrCount >= 2) {
                    float x0 = ev.getX(0), y0 = ev.getY(0);
                    float x1 = ev.getX(1), y1 = ev.getY(1);
                    float curDist = (float) Math.hypot(x1 - x0, y1 - y0);
                    float midX = (x0 + x1) / 2f;
                    float midY = (y0 + y1) / 2f;
                    float dMidX = midX - twoLastMidX;
                    float dMidY = midY - twoLastMidY;
                    twoLastMidX = midX;
                    twoLastMidY = midY;
                    twoMoved += Math.abs(dMidX) + Math.abs(dMidY) + Math.abs(curDist - pinchStartDist) * 0.2f;

                    float ratio = curDist / pinchStartDist;
                    if (Math.abs(ratio - 1f) > 0.14f || zoom > 1.05f) {
                        twoIsPinch = true;
                    }

                    if (twoIsPinch) {
                        zoom = Math.max(1.0f, Math.min(4.0f, pinchStartZoom * ratio));
                        panX = twoStartPanX + (midX - twoStartMidX);
                        panY = twoStartPanY + (midY - twoStartMidY);
                        clampPan();
                        renderCurrentFrame();
                        if (inputListener != null) inputListener.onZoomChanged(zoom);
                    } else if (canControl) {
                        twoScrollAccum += dMidY;
                        if (Math.abs(twoScrollAccum) >= 24f) {
                            int steps = (int) (twoScrollAccum / 24f);
                            twoScrollAccum -= steps * 24f;
                            if (inputListener != null) {
                                inputListener.onMouseEvent(Protocol.MOUSE_WHEEL, Protocol.BTN_LEFT, curX, curY, steps * 120);
                            }
                        }
                    }
                }
                return true;
            }

            case MotionEvent.ACTION_UP:
            case MotionEvent.ACTION_CANCEL: {
                mainHandler.removeCallbacks(longPressRunnable);
                long elapsed = System.currentTimeMillis() - touchStartTime;

                if (touchCount == 1) {
                    if (isDraggingLeft) {
                        if (inputListener != null) {
                            inputListener.onMouseEvent(Protocol.MOUSE_UP, Protocol.BTN_LEFT, curX, curY, 0);
                        }
                        isDraggingLeft = false;
                    } else if (!longPressFired && elapsed < 260 && totalMoved < 26f && canControl) {
                        if (!trackpadMode) {
                            curX = mapScreenToNormX(lastX);
                            curY = mapScreenToNormY(lastY);
                        }
                        if (inputListener != null) {
                            inputListener.onMouseEvent(Protocol.MOUSE_DOWN, Protocol.BTN_LEFT, curX, curY, 0);
                            inputListener.onMouseEvent(Protocol.MOUSE_UP, Protocol.BTN_LEFT, curX, curY, 0);
                        }
                        lastTapTime = System.currentTimeMillis();
                    }
                } else if (touchCount == 2) {
                    if (!twoIsPinch && elapsed < 260 && twoMoved < 40f && canControl) {
                        vibrate(20);
                        if (inputListener != null) {
                            inputListener.onMouseEvent(Protocol.MOUSE_DOWN, Protocol.BTN_RIGHT, curX, curY, 0);
                            inputListener.onMouseEvent(Protocol.MOUSE_UP, Protocol.BTN_RIGHT, curX, curY, 0);
                        }
                    }
                }
                touchCount = 0;
                return true;
            }
        }
        return super.onTouchEvent(ev);
    }

    private void vibrate(long ms) {
        try {
            Vibrator v = (Vibrator) getContext().getSystemService(Context.VIBRATOR_SERVICE);
            if (v != null) v.vibrate(ms);
        } catch (Exception ignored) {}
    }

    @Override
    public void surfaceCreated(SurfaceHolder holder) {
        surfaceReady = true;
        renderCurrentFrame();
    }

    @Override
    public void surfaceChanged(SurfaceHolder holder, int format, int width, int height) {
        renderCurrentFrame();
    }

    @Override
    public void surfaceDestroyed(SurfaceHolder holder) {
        surfaceReady = false;
    }
}
