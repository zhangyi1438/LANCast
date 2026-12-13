package com.lancast.app;

import android.media.AudioAttributes;
import android.media.AudioFormat;
import android.media.AudioTrack;
import android.os.Build;
import java.util.concurrent.ArrayBlockingQueue;

public class AudioPlayer {
    private static class PcmChunk {
        final byte[] data;
        final int sampleRate;
        final int channels;

        PcmChunk(byte[] data, int sampleRate, int channels) {
            this.data = data;
            this.sampleRate = sampleRate;
            this.channels = channels;
        }
    }

    private final ArrayBlockingQueue<PcmChunk> queue = new ArrayBlockingQueue<>(8);
    private Thread playThread;
    private AudioTrack track;
    private int curRate;
    private int curChannels;
    private volatile boolean running;
    private volatile boolean muted;

    public void setMuted(boolean muted) {
        this.muted = muted;
        if (muted) queue.clear();
    }

    public boolean isMuted() {
        return muted;
    }

    public void start() {
        if (running) return;
        running = true;
        playThread = new Thread(this::playLoop, "LanCast-AudioPlay");
        playThread.setDaemon(true);
        playThread.start();
    }

    public void enqueue(byte[] pcm16, int sampleRate, int channels) {
        if (!running || muted || pcm16 == null || pcm16.length == 0) return;
        // Drop oldest packet if audio queue is full to prevent audio lag buildup
        if (queue.remainingCapacity() == 0) {
            queue.poll();
        }
        queue.offer(new PcmChunk(pcm16, sampleRate, channels));
    }

    public void stop() {
        running = false;
        queue.clear();
        if (playThread != null) {
            playThread.interrupt();
            playThread = null;
        }
        releaseTrack();
    }

    private void playLoop() {
        while (running) {
            try {
                PcmChunk chunk = queue.take();
                if (muted) continue;
                ensureTrack(chunk.sampleRate, chunk.channels);
                if (track != null) {
                    track.write(chunk.data, 0, chunk.data.length);
                }
            } catch (InterruptedException e) {
                break;
            } catch (Exception ignored) {
            }
        }
        releaseTrack();
    }

    private void ensureTrack(int sampleRate, int channels) {
        if (track != null && curRate == sampleRate && curChannels == channels) {
            return;
        }
        releaseTrack();
        try {
            int chMask = (channels == 1) ? AudioFormat.CHANNEL_OUT_MONO : AudioFormat.CHANNEL_OUT_STEREO;
            int minBuf = AudioTrack.getMinBufferSize(sampleRate, chMask, AudioFormat.ENCODING_PCM_16BIT);
            int bufSize = Math.max(minBuf, 4096);

            AudioAttributes attrs = new AudioAttributes.Builder()
                .setUsage(AudioAttributes.USAGE_MEDIA)
                .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                .build();

            AudioFormat fmt = new AudioFormat.Builder()
                .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                .setSampleRate(sampleRate)
                .setChannelMask(chMask)
                .build();

            AudioTrack.Builder builder = new AudioTrack.Builder()
                .setAudioAttributes(attrs)
                .setAudioFormat(fmt)
                .setBufferSizeInBytes(bufSize)
                .setTransferMode(AudioTrack.MODE_STREAM);

            if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.O) {
                builder.setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY);
            }

            track = builder.build();
            track.play();
            curRate = sampleRate;
            curChannels = channels;
        } catch (Exception e) {
            releaseTrack();
        }
    }

    private void releaseTrack() {
        if (track != null) {
            try { track.stop(); } catch (Exception ignored) {}
            try { track.release(); } catch (Exception ignored) {}
            track = null;
        }
        curRate = 0;
        curChannels = 0;
    }
}
