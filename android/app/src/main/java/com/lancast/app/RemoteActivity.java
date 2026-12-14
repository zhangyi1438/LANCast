package com.lancast.app;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ClipData;
import android.content.ClipboardManager;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ActivityInfo;
import android.content.res.Configuration;
import android.database.Cursor;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.OpenableColumns;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewGroup;
import android.view.WindowManager;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.Button;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.HorizontalScrollView;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.SeekBar;
import android.widget.TextView;
import android.widget.Toast;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.ArrayList;
import java.util.HashMap;
import java.util.List;
import java.util.Map;
import java.util.concurrent.atomic.AtomicInteger;
import java.util.concurrent.atomic.AtomicLong;

public class RemoteActivity extends Activity implements LanCastClient.Listener, RemoteCanvasView.InputListener {
    private static final int REQ_UPLOAD_FILE = 1001;
    private static final int REQ_DOWNLOAD_FILE = 1002;
    private static final long AUTO_HIDE_DELAY_MS = 4000L;

    private LanCastClient client;
    private AudioPlayer audioPlayer;
    private RemoteCanvasView canvasView;

    private TextView tvHud;
    private LinearLayout dockBar;
    private LinearLayout keyBar;
    private EditText etIme;
    private Button btnMode;
    private Button btnLeft;
    private Button btnZoom;
    private TextView fabMenu;

    private final Handler uiHandler = new Handler(Looper.getMainLooper());
    private final AtomicInteger frameCounter = new AtomicInteger(0);
    private final AtomicLong byteCounter = new AtomicLong(0);

    private String host;
    private int port;
    private String password;
    private String machineName = "Host";
    private boolean canControl;
    private boolean audioOn = true;
    private boolean dockVisible = true;
    private boolean autoHideMenu = true;
    private boolean overlayHidden = false;
    private boolean dragHoldLock = false;
    private boolean isLandscape = false;
    private int monitorIndex = 0;
    private int quality = 85;
    private int targetFps = 45;
    private int scalePercent = 100;
    private float sensitivity = 1.4f;
    private int lastRtt = -1;
    private int lastW = 0, lastH = 0;
    private String lastRemoteClip = "";
    private String pendingDownloadName = null;
    private List<Protocol.MonitorInfo> monitors = new ArrayList<>();

    private final Map<Integer, Boolean> latchedMods = new HashMap<>();
    private final List<Button> modButtons = new ArrayList<>();

    private final Runnable autoHideRunnable = new Runnable() {
        @Override
        public void run() {
            hideOverlaysAnimated();
        }
    };

    private final Runnable statsTicker = new Runnable() {
        @Override
        public void run() {
            int fps = frameCounter.getAndSet(0);
            long bytes = byteCounter.getAndSet(0);
            String mode = canvasView != null && canvasView.isTrackpadMode() ? "触控板" : "直触";
            String rtt = lastRtt >= 0 ? (lastRtt + "ms") : "--";
            String kb = (bytes / 1024) + "KB/s";
            String res = lastW > 0 ? (" · " + lastW + "x" + lastH) : "";
            if (tvHud != null) {
                tvHud.setText(mode + " · " + fps + " FPS" + res + " · " + rtt + " · " + kb);
            }
            uiHandler.postDelayed(this, 1000);
        }
    };

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        enterImmersiveMode();

        host = getIntent().getStringExtra("host");
        port = getIntent().getIntExtra("port", 19527);
        password = getIntent().getStringExtra("password");
        if (host == null || host.isEmpty()) {
            finish();
            return;
        }

        buildUi();

        audioPlayer = new AudioPlayer();
        audioPlayer.start();

        client = new LanCastClient(this);
        client.connectAsync(host, port, password);

        uiHandler.postDelayed(statsTicker, 1000);
        scheduleAutoHide();
    }

    @Override
    protected void onDestroy() {
        super.onDestroy();
        uiHandler.removeCallbacks(statsTicker);
        uiHandler.removeCallbacks(autoHideRunnable);
        if (client != null) client.disconnect();
        if (audioPlayer != null) audioPlayer.stop();
        if (canvasView != null) canvasView.release();
    }

    @Override
    public void onWindowFocusChanged(boolean hasFocus) {
        super.onWindowFocusChanged(hasFocus);
        if (hasFocus) enterImmersiveMode();
    }

    @Override
    public void onConfigurationChanged(Configuration newConfig) {
        super.onConfigurationChanged(newConfig);
        enterImmersiveMode();
        if (fabMenu != null) {
            fabMenu.post(() -> {
                View p = (View) fabMenu.getParent();
                if (p != null && p.getWidth() > 0 && p.getHeight() > 0) {
                    float maxX = Math.max(0, p.getWidth() - fabMenu.getWidth() - dp(8));
                    float maxY = Math.max(0, p.getHeight() - fabMenu.getHeight() - dp(8));
                    fabMenu.setX(Math.max(dp(8), Math.min(maxX, fabMenu.getX())));
                    fabMenu.setY(Math.max(dp(8), Math.min(maxY, fabMenu.getY())));
                }
            });
        }
    }

    private void enterImmersiveMode() {
        View decor = getWindow().getDecorView();
        decor.setSystemUiVisibility(
            View.SYSTEM_UI_FLAG_IMMERSIVE_STICKY
            | View.SYSTEM_UI_FLAG_FULLSCREEN
            | View.SYSTEM_UI_FLAG_HIDE_NAVIGATION
            | View.SYSTEM_UI_FLAG_LAYOUT_STABLE
            | View.SYSTEM_UI_FLAG_LAYOUT_FULLSCREEN
            | View.SYSTEM_UI_FLAG_LAYOUT_HIDE_NAVIGATION);
    }

    private int dp(int v) {
        return Math.round(v * getResources().getDisplayMetrics().density);
    }

    private GradientDrawable roundBg(int color, int radiusDp, int strokeColor) {
        GradientDrawable gd = new GradientDrawable();
        gd.setColor(color);
        gd.setCornerRadius(dp(radiusDp));
        if (strokeColor != 0) gd.setStroke(dp(1), strokeColor);
        return gd;
    }

    private void buildUi() {
        FrameLayout root = new FrameLayout(this);
        root.setBackgroundColor(Color.rgb(4, 8, 18));

        // 1. Fullscreen Remote SurfaceView
        canvasView = new RemoteCanvasView(this, this);
        root.addView(canvasView, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.MATCH_PARENT));

        // 2. Top-left translucent HUD pill
        tvHud = new TextView(this);
        tvHud.setText("正在连接 " + host + ":" + port + " ...");
        tvHud.setTextColor(Color.parseColor("#CBD5E1"));
        tvHud.setTextSize(11);
        tvHud.setPadding(dp(10), dp(4), dp(10), dp(4));
        tvHud.setBackground(roundBg(Color.argb(175, 15, 23, 42), 14, Color.argb(80, 148, 163, 184)));
        FrameLayout.LayoutParams hudLp = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WRAP_CONTENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.TOP | Gravity.START);
        hudLp.setMargins(dp(10), dp(10), 0, 0);
        root.addView(tvHud, hudLp);

        // 3. Draggable Floating Menu Ball
        fabMenu = new TextView(this);
        fabMenu.setText("☰");
        fabMenu.setTextColor(Color.WHITE);
        fabMenu.setTextSize(18);
        fabMenu.setGravity(Gravity.CENTER);
        fabMenu.setBackground(roundBg(Color.argb(215, 37, 99, 235), 24, Color.argb(180, 147, 197, 253)));
        FrameLayout.LayoutParams fabLp = new FrameLayout.LayoutParams(dp(46), dp(46), Gravity.END | Gravity.CENTER_VERTICAL);
        fabLp.setMargins(0, 0, dp(12), 0);
        attachFabDrag(fabMenu);
        root.addView(fabMenu, fabLp);

        // 4. Bottom Dock Bar
        dockBar = new LinearLayout(this);
        dockBar.setOrientation(LinearLayout.HORIZONTAL);
        dockBar.setPadding(dp(6), dp(5), dp(6), dp(5));
        dockBar.setBackground(roundBg(Color.argb(225, 19, 28, 49), 12, Color.parseColor("#263554")));

        btnMode = createDockButton("触控板", true);
        btnMode.setOnClickListener(v -> { toggleTouchMode(); scheduleAutoHide(); });
        dockBar.addView(btnMode, dockBtnLp());

        btnLeft = createDockButton("左键", false);
        btnLeft.setOnClickListener(v -> {
            if (!canControl) return;
            scheduleAutoHide();
            if (dragHoldLock) {
                dragHoldLock = false;
                btnLeft.setText("左键");
                btnLeft.setBackground(roundBg(Color.parseColor("#1B2742"), 8, Color.parseColor("#263554")));
                client.sendMouseEvent(Protocol.MOUSE_UP, Protocol.BTN_LEFT, canvasView.getCurX(), canvasView.getCurY(), 0);
            } else {
                client.sendMouseEvent(Protocol.MOUSE_DOWN, Protocol.BTN_LEFT, canvasView.getCurX(), canvasView.getCurY(), 0);
                client.sendMouseEvent(Protocol.MOUSE_UP, Protocol.BTN_LEFT, canvasView.getCurX(), canvasView.getCurY(), 0);
            }
        });
        btnLeft.setOnLongClickListener(v -> {
            if (!canControl) return true;
            dragHoldLock = !dragHoldLock;
            btnLeft.setText(dragHoldLock ? "拖拽中" : "左键");
            btnLeft.setBackground(roundBg(Color.parseColor(dragHoldLock ? "#059669" : "#1B2742"), 8, Color.parseColor("#34D399")));
            client.sendMouseEvent(dragHoldLock ? Protocol.MOUSE_DOWN : Protocol.MOUSE_UP, Protocol.BTN_LEFT,
                canvasView.getCurX(), canvasView.getCurY(), 0);
            toast(dragHoldLock ? "已按住左键（滑动触控板拖拽）" : "已松开左键");
            if (dragHoldLock) uiHandler.removeCallbacks(autoHideRunnable);
            else scheduleAutoHide();
            return true;
        });
        dockBar.addView(btnLeft, dockBtnLp());

        Button btnRight = createDockButton("右键", false);
        btnRight.setOnClickListener(v -> {
            if (!canControl) return;
            scheduleAutoHide();
            client.sendMouseEvent(Protocol.MOUSE_DOWN, Protocol.BTN_RIGHT, canvasView.getCurX(), canvasView.getCurY(), 0);
            client.sendMouseEvent(Protocol.MOUSE_UP, Protocol.BTN_RIGHT, canvasView.getCurX(), canvasView.getCurY(), 0);
        });
        dockBar.addView(btnRight, dockBtnLp());

        Button btnKey = createDockButton("键盘", false);
        btnKey.setOnClickListener(v -> toggleKeyBar());
        dockBar.addView(btnKey, dockBtnLp());

        btnZoom = createDockButton("1.0x", false);
        btnZoom.setOnClickListener(v -> {
            scheduleAutoHide();
            if (canvasView.getZoom() > 1.05f) canvasView.resetZoom();
            else { canvasView.setZoom(2.0f); toast("已放大 2.0x（双指可缩放平移）"); }
        });
        dockBar.addView(btnZoom, dockBtnLp());

        Button btnRotate = createDockButton("横屏", false);
        btnRotate.setOnClickListener(v -> { toggleOrientation(btnRotate); scheduleAutoHide(); });
        dockBar.addView(btnRotate, dockBtnLp());

        Button btnMore = createDockButton("更多", false);
        btnMore.setOnClickListener(v -> showControlMenu());
        dockBar.addView(btnMore, dockBtnLp());

        FrameLayout.LayoutParams dockLp = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.BOTTOM);
        dockLp.setMargins(dp(8), 0, dp(8), dp(8));
        root.addView(dockBar, dockLp);

        // 5. Native IME Input + Virtual Function Keys Bar (Hidden by default)
        keyBar = buildKeyBar();
        keyBar.setVisibility(View.GONE);
        FrameLayout.LayoutParams keyLp = new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT, Gravity.BOTTOM);
        root.addView(keyBar, keyLp);

        setContentView(root);
    }

    private LinearLayout.LayoutParams dockBtnLp() {
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, dp(36), 1f);
        lp.setMargins(dp(2), 0, dp(2), 0);
        return lp;
    }

    private Button createDockButton(String text, boolean active) {
        Button b = new Button(this);
        b.setText(text);
        b.setTextColor(Color.WHITE);
        b.setTextSize(11);
        b.setAllCaps(false);
        b.setPadding(0, 0, 0, 0);
        b.setBackground(roundBg(Color.parseColor(active ? "#1D4ED8" : "#1B2742"), 8, Color.parseColor(active ? "#60A5FA" : "#263554")));
        return b;
    }

    private LinearLayout buildKeyBar() {
        LinearLayout bar = new LinearLayout(this);
        bar.setOrientation(LinearLayout.VERTICAL);
        bar.setBackgroundColor(Color.argb(245, 15, 23, 42));
        bar.setPadding(dp(8), dp(8), dp(8), dp(8));

        LinearLayout imeRow = new LinearLayout(this);
        imeRow.setOrientation(LinearLayout.HORIZONTAL);
        bar.addView(imeRow);

        etIme = new EditText(this);
        etIme.setHint("输入中/英文，点发送直接键入电脑光标处...");
        etIme.setHintTextColor(Color.parseColor("#64748B"));
        etIme.setTextColor(Color.WHITE);
        etIme.setTextSize(14);
        etIme.setSingleLine(true);
        etIme.setImeOptions(EditorInfo.IME_ACTION_SEND);
        etIme.setPadding(dp(10), 0, dp(10), 0);
        etIme.setBackground(roundBg(Color.parseColor("#020617"), 8, Color.parseColor("#334155")));
        etIme.setOnEditorActionListener((v, actionId, event) -> {
            sendImeText();
            return true;
        });
        LinearLayout.LayoutParams etLp = new LinearLayout.LayoutParams(0, dp(40), 1f);
        etLp.rightMargin = dp(6);
        imeRow.addView(etIme, etLp);

        Button btnSend = new Button(this);
        btnSend.setText("发送");
        btnSend.setTextColor(Color.WHITE);
        btnSend.setTextSize(12);
        btnSend.setAllCaps(false);
        btnSend.setBackground(roundBg(Color.parseColor("#059669"), 8, 0));
        btnSend.setOnClickListener(v -> sendImeText());
        LinearLayout.LayoutParams sLp = new LinearLayout.LayoutParams(dp(58), dp(40));
        sLp.rightMargin = dp(6);
        imeRow.addView(btnSend, sLp);

        Button btnClose = new Button(this);
        btnClose.setText("收起");
        btnClose.setTextColor(Color.WHITE);
        btnClose.setTextSize(12);
        btnClose.setAllCaps(false);
        btnClose.setBackground(roundBg(Color.parseColor("#334155"), 8, 0));
        btnClose.setOnClickListener(v -> hideKeyBar());
        imeRow.addView(btnClose, new LinearLayout.LayoutParams(dp(54), dp(40)));

        // Virtual function keys strip
        HorizontalScrollView hsv = new HorizontalScrollView(this);
        hsv.setHorizontalScrollBarEnabled(false);
        LinearLayout.LayoutParams hsvLp = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        hsvLp.topMargin = dp(6);
        bar.addView(hsv, hsvLp);

        LinearLayout vrow = new LinearLayout(this);
        vrow.setOrientation(LinearLayout.HORIZONTAL);
        hsv.addView(vrow);

        addModKey(vrow, "Ctrl", 0x11);
        addModKey(vrow, "Alt", 0x12);
        addModKey(vrow, "Shift", 0x10);
        addModKey(vrow, "Win", 0x5B);
        addTapKey(vrow, "Esc", 0x1B);
        addTapKey(vrow, "Tab", 0x09);
        addTapKey(vrow, "退格", 0x08);
        addTapKey(vrow, "回车", 0x0D);
        addTapKey(vrow, "空格", 0x20);
        addTapKey(vrow, "←", 0x25);
        addTapKey(vrow, "↑", 0x26);
        addTapKey(vrow, "↓", 0x28);
        addTapKey(vrow, "→", 0x27);
        addTapKey(vrow, "Del", 0x2E);
        addTapKey(vrow, "Home", 0x24);
        addTapKey(vrow, "End", 0x23);
        addShortcutKey(vrow, "复制", "ctrl_c");
        addShortcutKey(vrow, "粘贴", "ctrl_v");
        addShortcutKey(vrow, "切窗口", "alt_tab");
        addShortcutKey(vrow, "桌面", "win_d");

        return bar;
    }

    private void addModKey(LinearLayout row, String label, int vk) {
        Button b = createVKeyBtn(label);
        b.setOnClickListener(v -> {
            if (!canControl) return;
            boolean next = !Boolean.TRUE.equals(latchedMods.get(vk));
            latchedMods.put(vk, next);
            b.setBackground(roundBg(Color.parseColor(next ? "#2563EB" : "#1B2742"), 7, Color.parseColor(next ? "#93C5FD" : "#334155")));
            client.sendKey(vk, next);
        });
        modButtons.add(b);
        row.addView(b);
    }

    private void addTapKey(LinearLayout row, String label, int vk) {
        Button b = createVKeyBtn(label);
        b.setOnClickListener(v -> {
            if (!canControl) return;
            client.sendKey(vk, true);
            client.sendKey(vk, false);
            releaseLatchedMods();
        });
        row.addView(b);
    }

    private void addShortcutKey(LinearLayout row, String label, String sc) {
        Button b = createVKeyBtn(label);
        b.setOnClickListener(v -> {
            if (canControl) client.sendShortcut(sc);
        });
        row.addView(b);
    }

    private Button createVKeyBtn(String label) {
        Button b = new Button(this);
        b.setText(label);
        b.setTextColor(Color.WHITE);
        b.setTextSize(12);
        b.setAllCaps(false);
        b.setMinimumWidth(dp(44));
        b.setMinWidth(dp(44));
        b.setPadding(dp(10), 0, dp(10), 0);
        b.setBackground(roundBg(Color.parseColor("#1B2742"), 7, Color.parseColor("#334155")));
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, dp(36));
        lp.rightMargin = dp(5);
        b.setLayoutParams(lp);
        return b;
    }

    private void releaseLatchedMods() {
        for (Map.Entry<Integer, Boolean> e : latchedMods.entrySet()) {
            if (Boolean.TRUE.equals(e.getValue())) {
                client.sendKey(e.getKey(), false);
                e.setValue(false);
            }
        }
        for (Button b : modButtons) {
            b.setBackground(roundBg(Color.parseColor("#1B2742"), 7, Color.parseColor("#334155")));
        }
    }

    private void sendImeText() {
        if (!canControl) { toast("当前仅观看模式"); return; }
        String text = etIme.getText().toString();
        if (!text.isEmpty()) {
            client.sendText(text);
            etIme.setText("");
        } else {
            client.sendKey(0x0D, true);
            client.sendKey(0x0D, false);
        }
    }

    private void toggleKeyBar() {
        if (keyBar.getVisibility() == View.VISIBLE) {
            hideKeyBar();
        } else {
            uiHandler.removeCallbacks(autoHideRunnable);
            keyBar.setVisibility(View.VISIBLE);
            dockBar.setVisibility(View.GONE);
            etIme.requestFocus();
            InputMethodManager imm = (InputMethodManager) getSystemService(Context.INPUT_METHOD_SERVICE);
            if (imm != null) imm.showSoftInput(etIme, InputMethodManager.SHOW_IMPLICIT);
        }
    }

    private void hideKeyBar() {
        keyBar.setVisibility(View.GONE);
        if (dockVisible && !overlayHidden) {
            dockBar.setVisibility(View.VISIBLE);
            dockBar.setAlpha(1f);
            dockBar.setTranslationY(0f);
        }
        InputMethodManager imm = (InputMethodManager) getSystemService(Context.INPUT_METHOD_SERVICE);
        if (imm != null) imm.hideSoftInputFromWindow(etIme.getWindowToken(), 0);
        enterImmersiveMode();
        scheduleAutoHide();
    }

    private void scheduleAutoHide() {
        uiHandler.removeCallbacks(autoHideRunnable);
        if (!autoHideMenu || dragHoldLock) return;
        if (keyBar != null && keyBar.getVisibility() == View.VISIBLE) return;
        uiHandler.postDelayed(autoHideRunnable, AUTO_HIDE_DELAY_MS);
    }

    private void showOverlaysAnimated() {
        overlayHidden = false;
        if (tvHud != null) {
            tvHud.animate().cancel();
            tvHud.setVisibility(View.VISIBLE);
            tvHud.animate().alpha(1f).setDuration(180).start();
        }
        if (dockBar != null && dockVisible && (keyBar == null || keyBar.getVisibility() != View.VISIBLE)) {
            dockBar.animate().cancel();
            dockBar.setVisibility(View.VISIBLE);
            dockBar.animate().alpha(1f).translationY(0f).setDuration(200).start();
        }
        if (fabMenu != null) {
            fabMenu.animate().cancel();
            fabMenu.animate().alpha(0.95f).scaleX(1f).scaleY(1f).translationX(0f).setDuration(180).start();
        }
        scheduleAutoHide();
    }

    private void hideOverlaysAnimated() {
        if (!autoHideMenu || dragHoldLock) return;
        if (keyBar != null && keyBar.getVisibility() == View.VISIBLE) return;
        overlayHidden = true;

        if (tvHud != null) {
            tvHud.animate().cancel();
            tvHud.animate().alpha(0f).setDuration(240).withEndAction(() -> {
                if (overlayHidden) tvHud.setVisibility(View.GONE);
            }).start();
        }
        if (dockBar != null && dockBar.getVisibility() == View.VISIBLE) {
            float slideDist = Math.max(dp(64), dockBar.getHeight() + dp(16));
            dockBar.animate().cancel();
            dockBar.animate().alpha(0f).translationY(slideDist).setDuration(240).withEndAction(() -> {
                if (overlayHidden) dockBar.setVisibility(View.GONE);
            }).start();
        }
        if (fabMenu != null) {
            View parent = (View) fabMenu.getParent();
            float tuckX = dp(18);
            if (parent != null && parent.getWidth() > 0 && (fabMenu.getX() + fabMenu.getWidth() / 2f) < parent.getWidth() / 2f) {
                tuckX = -dp(18);
            }
            fabMenu.animate().cancel();
            fabMenu.animate().alpha(0.28f).scaleX(0.84f).scaleY(0.84f).translationX(tuckX).setDuration(260).start();
        }
    }

    private void toggleTouchMode() {
        boolean next = !canvasView.isTrackpadMode();
        canvasView.setTrackpadMode(next);
        btnMode.setText(next ? "触控板" : "直触");
        btnMode.setBackground(roundBg(Color.parseColor(next ? "#1D4ED8" : "#1B2742"), 8, Color.parseColor(next ? "#60A5FA" : "#263554")));
        toast(next ? "触控板模式：单指移光标，双击按住拖拽，双指右键/滚轮" : "直触模式：点哪控哪，长按右键");
    }

    private void toggleOrientation(Button btn) {
        isLandscape = !isLandscape;
        setRequestedOrientation(isLandscape
            ? ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
            : ActivityInfo.SCREEN_ORIENTATION_PORTRAIT);
        btn.setText(isLandscape ? "竖屏" : "横屏");
    }

    private void attachFabDrag(View fab) {
        fab.setOnTouchListener(new View.OnTouchListener() {
            float downRawX, downRawY, startX, startY, moved;
            @Override
            public boolean onTouch(View v, MotionEvent e) {
                switch (e.getAction()) {
                    case MotionEvent.ACTION_DOWN:
                        uiHandler.removeCallbacks(autoHideRunnable);
                        v.animate().cancel();
                        v.setAlpha(0.95f);
                        v.setScaleX(1f);
                        v.setScaleY(1f);
                        v.setTranslationX(0f);
                        downRawX = e.getRawX(); downRawY = e.getRawY();
                        startX = v.getX(); startY = v.getY(); moved = 0;
                        return true;
                    case MotionEvent.ACTION_MOVE:
                        float dx = e.getRawX() - downRawX;
                        float dy = e.getRawY() - downRawY;
                        moved += Math.abs(dx) + Math.abs(dy);
                        View parent = (View) v.getParent();
                        v.setX(Math.max(0, Math.min(parent.getWidth() - v.getWidth(), startX + dx)));
                        v.setY(Math.max(0, Math.min(parent.getHeight() - v.getHeight(), startY + dy)));
                        return true;
                    case MotionEvent.ACTION_UP:
                        // Snap to nearest horizontal edge cleanly
                        View p = (View) v.getParent();
                        if (p != null && p.getWidth() > 0 && moved >= 24) {
                            float targetX = (v.getX() + v.getWidth() / 2f) < (p.getWidth() / 2f)
                                ? dp(8) : (p.getWidth() - v.getWidth() - dp(8));
                            v.animate().x(targetX).setDuration(160).start();
                        }
                        if (moved < 24) {
                            if (overlayHidden) {
                                showOverlaysAnimated();
                            } else {
                                showControlMenu();
                            }
                        } else {
                            scheduleAutoHide();
                        }
                        return true;
                }
                return false;
            }
        });
    }

    private void showControlMenu() {
        uiHandler.removeCallbacks(autoHideRunnable);
        String[] items = new String[] {
            "切换触控模式（当前: " + (canvasView.isTrackpadMode() ? "触控板" : "直触") + "）",
            "系统音频（当前: " + (audioOn ? "开启" : "静音") + "）",
            "画质 / 帧率 / 分辨率与灵敏度设置...",
            "切换显示器（共 " + Math.max(1, monitors.size()) + " 屏）",
            "剪贴板双向同步 & 文本直输...",
            "局域网文件上传 / 下载...",
            "快捷组合键（Win / 任务管理器 / 锁屏等）...",
            "菜单自动隐藏（当前: " + (autoHideMenu ? "开启 (4秒)" : "关闭") + "）",
            (dockVisible ? "隐藏底部快捷栏（纯全屏）" : "显示底部快捷栏"),
            "重置画面缩放 (1.0x)",
            "断开连接并返回"
        };

        new AlertDialog.Builder(this)
            .setTitle("LanCast - " + machineName + " (" + (canControl ? "完全控制" : "仅观看") + ")")
            .setItems(items, (dialog, which) -> {
                switch (which) {
                    case 0: toggleTouchMode(); break;
                    case 1:
                        audioOn = !audioOn;
                        audioPlayer.setMuted(!audioOn);
                        pushSettings();
                        toast(audioOn ? "已开启系统声音" : "已静音");
                        break;
                    case 2: showVideoSettingsDialog(); break;
                    case 3: showMonitorPicker(); break;
                    case 4: showClipboardDialog(); break;
                    case 5: showFileTransferDialog(); break;
                    case 6: showShortcutsDialog(); break;
                    case 7:
                        autoHideMenu = !autoHideMenu;
                        if (autoHideMenu) {
                            toast("已开启菜单自动隐藏（4秒无操作自动收起）");
                            scheduleAutoHide();
                        } else {
                            toast("已关闭自动隐藏（菜单常驻显示）");
                            showOverlaysAnimated();
                        }
                        break;
                    case 8:
                        dockVisible = !dockVisible;
                        dockBar.setVisibility(dockVisible ? View.VISIBLE : View.GONE);
                        if (dockVisible) {
                            dockBar.setAlpha(1f);
                            dockBar.setTranslationY(0f);
                        }
                        break;
                    case 9: canvasView.resetZoom(); break;
                    case 10: finish(); break;
                }
            })
            .setOnDismissListener(d -> scheduleAutoHide())
            .show();
    }

    private void showVideoSettingsDialog() {
        ScrollView sv = new ScrollView(this);
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setPadding(dp(20), dp(14), dp(20), dp(10));
        sv.addView(box);

        // Quick Quality Presets
        TextView lblPreset = new TextView(this);
        lblPreset.setText("一键画质与帧率预设");
        lblPreset.setTextColor(Color.parseColor("#93C5FD"));
        box.addView(lblPreset);

        LinearLayout presetRow = new LinearLayout(this);
        presetRow.setOrientation(LinearLayout.HORIZONTAL);
        presetRow.setPadding(0, dp(6), 0, dp(12));
        String[] pLabels = new String[] { "超清原画", "高帧丝滑", "弱网省流" };
        int[][] pVals = new int[][] { { 100, 88, 35 }, { 100, 82, 60 }, { 75, 74, 45 } };
        for (int i = 0; i < pLabels.length; i++) {
            final int[] pv = pVals[i];
            final String pl = pLabels[i];
            Button pb = new Button(this);
            pb.setText(pl);
            pb.setTextColor(Color.WHITE);
            pb.setTextSize(12);
            pb.setAllCaps(false);
            pb.setBackground(roundBg(Color.parseColor("#1D4ED8"), 8, 0));
            pb.setOnClickListener(v -> {
                scalePercent = pv[0];
                quality = pv[1];
                targetFps = pv[2];
                pushSettings();
                toast("已切换: " + pl + " (" + scalePercent + "% / Q" + quality + " / " + targetFps + "FPS)");
            });
            LinearLayout.LayoutParams plp = new LinearLayout.LayoutParams(0, dp(36), 1f);
            plp.rightMargin = dp(6);
            presetRow.addView(pb, plp);
        }
        box.addView(presetRow);

        // Scale buttons
        TextView lblScale = new TextView(this);
        lblScale.setText("画面缩放比例（当前: " + scalePercent + "%）");
        lblScale.setTextColor(Color.WHITE);
        box.addView(lblScale);

        LinearLayout scaleRow = new LinearLayout(this);
        scaleRow.setOrientation(LinearLayout.HORIZONTAL);
        scaleRow.setPadding(0, dp(6), 0, dp(12));
        int[] scales = new int[] { 100, 75, 50 };
        for (int sc : scales) {
            Button b = new Button(this);
            b.setText(sc + "%");
            b.setTextColor(Color.WHITE);
            b.setBackground(roundBg(Color.parseColor(sc == scalePercent ? "#2563EB" : "#334155"), 8, 0));
            b.setOnClickListener(v -> {
                scalePercent = sc;
                lblScale.setText("画面缩放比例（当前: " + scalePercent + "%）");
                pushSettings();
            });
            LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(0, dp(36), 1f);
            lp.rightMargin = dp(6);
            scaleRow.addView(b, lp);
        }
        box.addView(scaleRow);

        // Quality
        TextView lblQ = new TextView(this);
        lblQ.setText("画质: " + quality);
        lblQ.setTextColor(Color.WHITE);
        box.addView(lblQ);
        SeekBar sbQ = new SeekBar(this);
        sbQ.setMax(72);
        sbQ.setProgress(Math.max(0, quality - 20));
        sbQ.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            public void onProgressChanged(SeekBar s, int p, boolean u) { quality = 20 + p; lblQ.setText("画质: " + quality); }
            public void onStartTrackingTouch(SeekBar s) {}
            public void onStopTrackingTouch(SeekBar s) { pushSettings(); }
        });
        box.addView(sbQ);

        // FPS
        TextView lblF = new TextView(this);
        lblF.setText("目标帧率: " + targetFps + " FPS");
        lblF.setTextColor(Color.WHITE);
        lblF.setPadding(0, dp(10), 0, 0);
        box.addView(lblF);
        SeekBar sbF = new SeekBar(this);
        sbF.setMax(55);
        sbF.setProgress(Math.max(0, targetFps - 5));
        sbF.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            public void onProgressChanged(SeekBar s, int p, boolean u) { targetFps = 5 + p; lblF.setText("目标帧率: " + targetFps + " FPS"); }
            public void onStartTrackingTouch(SeekBar s) {}
            public void onStopTrackingTouch(SeekBar s) { pushSettings(); }
        });
        box.addView(sbF);

        // Sensitivity
        TextView lblS = new TextView(this);
        lblS.setText(String.format("触控板灵敏度: %.1fx", sensitivity));
        lblS.setTextColor(Color.WHITE);
        lblS.setPadding(0, dp(10), 0, 0);
        box.addView(lblS);
        SeekBar sbS = new SeekBar(this);
        sbS.setMax(24);
        sbS.setProgress(Math.max(0, Math.round(sensitivity * 10) - 6));
        sbS.setOnSeekBarChangeListener(new SeekBar.OnSeekBarChangeListener() {
            public void onProgressChanged(SeekBar s, int p, boolean u) {
                sensitivity = (6 + p) / 10f;
                canvasView.setSensitivity(sensitivity);
                lblS.setText(String.format("触控板灵敏度: %.1fx", sensitivity));
            }
            public void onStartTrackingTouch(SeekBar s) {}
            public void onStopTrackingTouch(SeekBar s) {}
        });
        box.addView(sbS);

        new AlertDialog.Builder(this)
            .setTitle("画质与操控参数")
            .setView(sv)
            .setPositiveButton("确定", null)
            .show();
    }

    private void showMonitorPicker() {
        if (monitors.isEmpty()) { toast("仅检测到 1 个显示器"); return; }
        String[] names = new String[monitors.size()];
        for (int i = 0; i < monitors.size(); i++) names[i] = monitors.get(i).name;
        new AlertDialog.Builder(this)
            .setTitle("选择远程显示器")
            .setSingleChoiceItems(names, monitorIndex, (d, which) -> {
                monitorIndex = monitors.get(which).index;
                pushSettings();
                d.dismiss();
            })
            .show();
    }

    private void showShortcutsDialog() {
        String[] labels = new String[] { "Win 开始菜单", "Win + D 显示桌面", "Win + E 文件管理器", "Alt + Tab 切换窗口", "Alt + F4 关闭窗口", "Ctrl+Shift+Esc 任务管理器", "Ctrl + C 复制", "Ctrl + V 粘贴", "PrintScreen 截屏", "锁定主机屏幕" };
        String[] codes = new String[] { "win", "win_d", "win_e", "alt_tab", "alt_f4", "ctrl_shift_esc", "ctrl_c", "ctrl_v", "print_screen", "lock" };
        new AlertDialog.Builder(this)
            .setTitle("发送系统快捷键")
            .setItems(labels, (d, which) -> {
                if (canControl) { client.sendShortcut(codes[which]); toast("已发送: " + labels[which]); }
                else toast("当前仅观看模式");
            })
            .show();
    }

    private void showClipboardDialog() {
        client.requestClipboard();
        EditText et = new EditText(this);
        et.setMinLines(4);
        et.setText(lastRemoteClip);
        et.setTextColor(Color.WHITE);
        et.setHint("在此输入或粘贴文本...");
        et.setHintTextColor(Color.parseColor("#64748B"));

        LinearLayout wrap = new LinearLayout(this);
        wrap.setPadding(dp(16), dp(10), dp(16), dp(4));
        wrap.addView(et, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT));

        new AlertDialog.Builder(this)
            .setTitle("剪贴板同步 & 文本直输")
            .setView(wrap)
            .setPositiveButton("发到电脑剪贴板", (d, w) -> {
                client.sendClipboard(et.getText().toString());
                toast("已发送到电脑剪贴板");
            })
            .setNeutralButton("直接键入光标", (d, w) -> {
                if (canControl) { client.sendText(et.getText().toString()); toast("已键入到电脑光标处"); }
                else toast("当前仅观看模式");
            })
            .setNegativeButton("复制到手机", (d, w) -> {
                ClipboardManager cm = (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
                if (cm != null) {
                    cm.setPrimaryClip(ClipData.newPlainText("LanCast", et.getText().toString()));
                    toast("已复制到手机剪贴板");
                }
            })
            .show();
    }

    private void showFileTransferDialog() {
        toast("正在读取电脑共享目录...");
        Thread t = new Thread(() -> {
            try {
                List<Protocol.SharedFileItem> files = client.listRemoteFiles();
                uiHandler.post(() -> showFileListAlert(files));
            } catch (Exception e) {
                uiHandler.post(() -> toast("读取共享目录失败: " + e.getMessage()));
            }
        }, "LanCast-ListFiles");
        t.setDaemon(true);
        t.start();
    }

    private void showFileListAlert(List<Protocol.SharedFileItem> files) {
        String[] labels = new String[files.size() + 1];
        labels[0] = "📤 上传手机文件 / 照片到电脑...";
        for (int i = 0; i < files.size(); i++) {
            Protocol.SharedFileItem f = files.get(i);
            labels[i + 1] = "📄 " + f.name + "  (" + formatSize(f.size) + ")";
        }

        new AlertDialog.Builder(this)
            .setTitle("局域网文件传输（共 " + files.size() + " 个文件）")
            .setItems(labels, (d, which) -> {
                if (which == 0) {
                    Intent pick = new Intent(Intent.ACTION_OPEN_DOCUMENT);
                    pick.addCategory(Intent.CATEGORY_OPENABLE);
                    pick.setType("*/*");
                    startActivityForResult(pick, REQ_UPLOAD_FILE);
                } else {
                    Protocol.SharedFileItem item = files.get(which - 1);
                    new AlertDialog.Builder(this)
                        .setTitle(item.name)
                        .setMessage("大小: " + formatSize(item.size) + "\n时间: " + item.modified)
                        .setPositiveButton("下载到手机", (d2, w2) -> {
                            pendingDownloadName = item.name;
                            Intent save = new Intent(Intent.ACTION_CREATE_DOCUMENT);
                            save.addCategory(Intent.CATEGORY_OPENABLE);
                            save.setType("*/*");
                            save.putExtra(Intent.EXTRA_TITLE, item.name);
                            startActivityForResult(save, REQ_DOWNLOAD_FILE);
                        })
                        .setNegativeButton("删除远程文件", (d2, w2) -> {
                            Thread del = new Thread(() -> {
                                try {
                                    client.deleteRemoteFile(item.name);
                                    uiHandler.post(() -> toast("已删除: " + item.name));
                                } catch (Exception e) {
                                    uiHandler.post(() -> toast("删除失败: " + e.getMessage()));
                                }
                            });
                            del.setDaemon(true);
                            del.start();
                        })
                        .setNeutralButton("取消", null)
                        .show();
                }
            })
            .setNegativeButton("关闭", null)
            .show();
    }

    @Override
    protected void onActivityResult(int requestCode, int resultCode, Intent data) {
        super.onActivityResult(requestCode, resultCode, data);
        if (resultCode != RESULT_OK || data == null || data.getData() == null) return;
        Uri uri = data.getData();

        if (requestCode == REQ_UPLOAD_FILE) {
            String name = queryFileName(uri);
            long size = queryFileSize(uri);
            toast("正在上传: " + name);
            Thread t = new Thread(() -> {
                try (InputStream is = getContentResolver().openInputStream(uri)) {
                    if (is == null) throw new Exception("无法读取文件");
                    client.uploadFile(name, is, size, null);
                    uiHandler.post(() -> toast("上传完成: " + name));
                } catch (Exception e) {
                    uiHandler.post(() -> toast("上传失败: " + e.getMessage()));
                }
            });
            t.setDaemon(true);
            t.start();
        } else if (requestCode == REQ_DOWNLOAD_FILE && pendingDownloadName != null) {
            String remoteName = pendingDownloadName;
            pendingDownloadName = null;
            toast("正在下载: " + remoteName);
            Thread t = new Thread(() -> {
                try (OutputStream os = getContentResolver().openOutputStream(uri)) {
                    if (os == null) throw new Exception("无法写入目标文件");
                    client.downloadFile(remoteName, os, null);
                    uiHandler.post(() -> toast("下载完成: " + remoteName));
                } catch (Exception e) {
                    uiHandler.post(() -> toast("下载失败: " + e.getMessage()));
                }
            });
            t.setDaemon(true);
            t.start();
        }
    }

    private String queryFileName(Uri uri) {
        String name = "upload_" + System.currentTimeMillis();
        try (Cursor c = getContentResolver().query(uri, null, null, null, null)) {
            if (c != null && c.moveToFirst()) {
                int idx = c.getColumnIndex(OpenableColumns.DISPLAY_NAME);
                if (idx >= 0) {
                    String n = c.getString(idx);
                    if (n != null && !n.isEmpty()) name = n;
                }
            }
        } catch (Exception ignored) {}
        return name;
    }

    private long queryFileSize(Uri uri) {
        try (Cursor c = getContentResolver().query(uri, null, null, null, null)) {
            if (c != null && c.moveToFirst()) {
                int idx = c.getColumnIndex(OpenableColumns.SIZE);
                if (idx >= 0 && !c.isNull(idx)) return c.getLong(idx);
            }
        } catch (Exception ignored) {}
        return -1;
    }

    private void pushSettings() {
        if (client != null && client.isConnected()) {
            client.sendSettings(monitorIndex, quality, targetFps, scalePercent, audioOn);
        }
    }

    private void toast(String msg) {
        Toast.makeText(this, msg, Toast.LENGTH_SHORT).show();
    }

    private static String formatSize(long bytes) {
        if (bytes < 1024) return bytes + " B";
        if (bytes < 1048576) return String.format("%.1f KB", bytes / 1024.0);
        if (bytes < 1073741824) return String.format("%.2f MB", bytes / 1048576.0);
        return String.format("%.2f GB", bytes / 1073741824.0);
    }

    // RemoteCanvasView.InputListener
    @Override
    public void onMouseMove(float nx, float ny) {
        if (canControl && client != null) client.sendMouseMoveFast(nx, ny);
    }

    @Override
    public void onMouseEvent(byte action, byte btn, float nx, float ny, int delta) {
        if (canControl && client != null) client.sendMouseEvent(action, btn, nx, ny, delta);
    }

    @Override
    public void onZoomChanged(float zoom) {
        uiHandler.post(() -> {
            if (btnZoom != null) btnZoom.setText(String.format("%.1fx", zoom));
        });
    }

    // LanCastClient.Listener
    @Override
    public void onAuthenticated(Protocol.AuthInfo info) {
        uiHandler.post(() -> {
            machineName = info.machineName;
            canControl = info.canControl;
            canvasView.setCanControl(canControl);
            monitors = info.monitors;
            monitorIndex = info.monitorIndex;
            quality = 85;
            targetFps = 45;
            scalePercent = 100;
            audioOn = info.audioEnabled;
            audioPlayer.setMuted(!audioOn);
            pushSettings();
            toast("已连接到 " + machineName + "（100% 原画质）");
            scheduleAutoHide();
        });
    }

    @Override
    public void onAuthFailed(String error) {
        uiHandler.post(() -> {
            toast(error);
            finish();
        });
    }

    @Override
    public void onVideoFrame(byte[] jpegBytes, int width, int height, int monIdx) {
        frameCounter.incrementAndGet();
        byteCounter.addAndGet(jpegBytes.length);
        lastW = width;
        lastH = height;
        canvasView.submitJpegFrame(jpegBytes);
    }

    @Override
    public void onVideoDelta(int width, int height, List<Protocol.VideoTile> tiles, int totalBytes) {
        frameCounter.incrementAndGet();
        byteCounter.addAndGet(totalBytes);
        lastW = width;
        lastH = height;
        canvasView.submitDeltaTiles(width, height, tiles);
    }

    @Override
    public void onAudioPacket(byte[] pcmBytes, int sampleRate, int channels) {
        if (audioOn && audioPlayer != null) {
            audioPlayer.enqueue(pcmBytes, sampleRate, channels);
        }
    }

    @Override
    public void onClipboardReceived(String text) {
        lastRemoteClip = text == null ? "" : text;
        uiHandler.post(() -> {
            try {
                ClipboardManager cm = (ClipboardManager) getSystemService(Context.CLIPBOARD_SERVICE);
                if (cm != null && !lastRemoteClip.isEmpty()) {
                    cm.setPrimaryClip(ClipData.newPlainText("LanCast", lastRemoteClip));
                }
            } catch (Exception ignored) {}
        });
    }

    @Override
    public void onMonitorsUpdated(List<Protocol.MonitorInfo> mons) {
        uiHandler.post(() -> monitors = mons);
    }

    @Override
    public void onPermissionChanged(boolean canCtrl) {
        uiHandler.post(() -> {
            canControl = canCtrl;
            canvasView.setCanControl(canCtrl);
            toast(canCtrl ? "主机已授予完全控制权限" : "主机已切换为仅观看模式");
        });
    }

    @Override
    public void onLatencyUpdated(int rttMs) {
        lastRtt = rttMs;
    }

    @Override
    public void onDisconnected(String reason) {
        uiHandler.post(() -> {
            if (!isFinishing()) {
                toast(reason);
                finish();
            }
        });
    }

    @Override
    public boolean onKeyDown(int keyCode, KeyEvent event) {
        if (keyCode == KeyEvent.KEYCODE_BACK) {
            if (keyBar.getVisibility() == View.VISIBLE) {
                hideKeyBar();
                return true;
            }
            if (overlayHidden) {
                showOverlaysAnimated();
                return true;
            }
            showControlMenu();
            return true;
        }
        return super.onKeyDown(keyCode, event);
    }
}
