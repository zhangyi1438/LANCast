package com.lancast.app;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Intent;
import android.content.SharedPreferences;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.text.InputType;
import android.view.Gravity;
import android.view.View;
import android.view.ViewGroup;
import android.widget.Button;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;
import android.widget.Toast;
import java.util.ArrayList;
import java.util.List;

public class MainActivity extends Activity implements LanDiscovery.Listener {
    private static final String PREFS = "lancast_prefs";

    private EditText etIp;
    private EditText etPort;
    private EditText etPassword;
    private TextView tvScanStatus;
    private LinearLayout deviceListContainer;

    private LanDiscovery discovery;
    private final Handler uiHandler = new Handler(Looper.getMainLooper());
    private List<Protocol.DiscoveredDevice> currentDevices = new ArrayList<>();

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        buildUi();
        loadSavedPrefs();
        discovery = new LanDiscovery(this, this);
    }

    @Override
    protected void onResume() {
        super.onResume();
        if (discovery != null) {
            discovery.start();
        }
    }

    @Override
    protected void onPause() {
        super.onPause();
        if (discovery != null) {
            discovery.stop();
        }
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
        ScrollView scroll = new ScrollView(this);
        scroll.setBackgroundColor(Color.parseColor("#0B1120"));
        scroll.setFillViewport(true);

        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setPadding(dp(16), dp(20), dp(16), dp(24));
        scroll.addView(root);

        // Header
        TextView title = new TextView(this);
        title.setText("LanCast 局域网远程桌面");
        title.setTextColor(Color.parseColor("#F1F5F9"));
        title.setTextSize(22);
        title.setTypeface(null, Typeface.BOLD);
        root.addView(title);

        TextView sub = new TextView(this);
        sub.setText("原生安卓客户端 · 自动发现局域网电脑 · 超低延迟操控");
        sub.setTextColor(Color.parseColor("#94A3B8"));
        sub.setTextSize(13);
        sub.setPadding(0, dp(4), 0, dp(16));
        root.addView(sub);

        // Card 1: Manual Connect
        LinearLayout manualCard = new LinearLayout(this);
        manualCard.setOrientation(LinearLayout.VERTICAL);
        manualCard.setBackground(roundBg(Color.parseColor("#131C31"), 14, Color.parseColor("#263554")));
        manualCard.setPadding(dp(16), dp(14), dp(16), dp(16));
        root.addView(manualCard);

        TextView card1Title = new TextView(this);
        card1Title.setText("连接远程电脑");
        card1Title.setTextColor(Color.parseColor("#93C5FD"));
        card1Title.setTextSize(15);
        card1Title.setTypeface(null, Typeface.BOLD);
        card1Title.setPadding(0, 0, 0, dp(10));
        manualCard.addView(card1Title);

        // IP + Port Row
        LinearLayout ipRow = new LinearLayout(this);
        ipRow.setOrientation(LinearLayout.HORIZONTAL);
        manualCard.addView(ipRow);

        etIp = createInput("电脑局域网 IP (如 192.168.1.100)", InputType.TYPE_CLASS_TEXT);
        LinearLayout.LayoutParams ipLp = new LinearLayout.LayoutParams(0, dp(44), 2.2f);
        ipLp.rightMargin = dp(8);
        ipRow.addView(etIp, ipLp);

        etPort = createInput("端口", InputType.TYPE_CLASS_NUMBER);
        etPort.setText("19527");
        LinearLayout.LayoutParams portLp = new LinearLayout.LayoutParams(0, dp(44), 1.0f);
        ipRow.addView(etPort, portLp);

        etPassword = createInput("访问密码（主机未开启密码可留空）", InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        LinearLayout.LayoutParams pwdLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(44));
        pwdLp.topMargin = dp(10);
        manualCard.addView(etPassword, pwdLp);

        Button btnConnect = new Button(this);
        btnConnect.setText("立即连接控制");
        btnConnect.setTextColor(Color.WHITE);
        btnConnect.setTextSize(15);
        btnConnect.setTypeface(null, Typeface.BOLD);
        btnConnect.setAllCaps(false);
        btnConnect.setBackground(roundBg(Color.parseColor("#10B981"), 10, 0));
        LinearLayout.LayoutParams btnLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(46));
        btnLp.topMargin = dp(12);
        btnConnect.setOnClickListener(v -> startConnect(etIp.getText().toString().trim(), etPort.getText().toString().trim(), etPassword.getText().toString()));
        manualCard.addView(btnConnect, btnLp);

        // Card 2: LAN Auto-Discovered Devices
        LinearLayout discCard = new LinearLayout(this);
        discCard.setOrientation(LinearLayout.VERTICAL);
        discCard.setBackground(roundBg(Color.parseColor("#131C31"), 14, Color.parseColor("#263554")));
        discCard.setPadding(dp(16), dp(14), dp(16), dp(16));
        LinearLayout.LayoutParams discLp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
        discLp.topMargin = dp(16);
        root.addView(discCard, discLp);

        LinearLayout discHeader = new LinearLayout(this);
        discHeader.setOrientation(LinearLayout.HORIZONTAL);
        discHeader.setGravity(Gravity.CENTER_VERTICAL);
        discCard.addView(discHeader);

        TextView card2Title = new TextView(this);
        card2Title.setText("局域网自动发现的主机");
        card2Title.setTextColor(Color.parseColor("#93C5FD"));
        card2Title.setTextSize(15);
        card2Title.setTypeface(null, Typeface.BOLD);
        discHeader.addView(card2Title, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WRAP_CONTENT, 1f));

        Button btnScan = new Button(this);
        btnScan.setText("刷新扫描");
        btnScan.setTextColor(Color.WHITE);
        btnScan.setTextSize(12);
        btnScan.setAllCaps(false);
        btnScan.setBackground(roundBg(Color.parseColor("#3B82F6"), 8, 0));
        btnScan.setPadding(dp(12), 0, dp(12), 0);
        btnScan.setOnClickListener(v -> {
            tvScanStatus.setText("正在扫描同一 Wi-Fi 下的 LanCast 主机...");
            if (discovery != null) discovery.sendProbeAsync();
        });
        discHeader.addView(btnScan, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WRAP_CONTENT, dp(34)));

        tvScanStatus = new TextView(this);
        tvScanStatus.setText("UDP 19528 自动监听中，请确保手机与电脑在同一 Wi-Fi...");
        tvScanStatus.setTextColor(Color.parseColor("#94A3B8"));
        tvScanStatus.setTextSize(12);
        tvScanStatus.setPadding(0, dp(6), 0, dp(10));
        discCard.addView(tvScanStatus);

        deviceListContainer = new LinearLayout(this);
        deviceListContainer.setOrientation(LinearLayout.VERTICAL);
        discCard.addView(deviceListContainer);

        renderDevices();
        setContentView(scroll);
    }

    private EditText createInput(String hint, int inputType) {
        EditText et = new EditText(this);
        et.setHint(hint);
        et.setHintTextColor(Color.parseColor("#64748B"));
        et.setTextColor(Color.parseColor("#F1F5F9"));
        et.setTextSize(14);
        et.setInputType(inputType);
        et.setSingleLine(true);
        et.setPadding(dp(12), 0, dp(12), 0);
        et.setBackground(roundBg(Color.parseColor("#0B1120"), 8, Color.parseColor("#334155")));
        return et;
    }

    private void loadSavedPrefs() {
        SharedPreferences sp = getSharedPreferences(PREFS, MODE_PRIVATE);
        etIp.setText(sp.getString("last_ip", ""));
        etPort.setText(sp.getString("last_port", "19527"));
        etPassword.setText(sp.getString("last_pwd", ""));
    }

    private void savePrefs(String ip, int port, String pwd) {
        getSharedPreferences(PREFS, MODE_PRIVATE).edit()
            .putString("last_ip", ip)
            .putString("last_port", String.valueOf(port))
            .putString("last_pwd", pwd)
            .apply();
    }

    private void startConnect(String ip, String portStr, String pwd) {
        if (ip.isEmpty()) {
            Toast.makeText(this, "请输入电脑的局域网 IP 地址", Toast.LENGTH_SHORT).show();
            return;
        }
        int port;
        try {
            port = Integer.parseInt(portStr);
            if (port <= 0 || port > 65535) throw new NumberFormatException();
        } catch (Exception e) {
            Toast.makeText(this, "端口号无效", Toast.LENGTH_SHORT).show();
            return;
        }
        savePrefs(ip, port, pwd);
        Intent intent = new Intent(this, RemoteActivity.class);
        intent.putExtra("host", ip);
        intent.putExtra("port", port);
        intent.putExtra("password", pwd);
        startActivity(intent);
    }

    @Override
    public void onDevicesUpdated(List<Protocol.DiscoveredDevice> devices) {
        uiHandler.post(() -> {
            currentDevices = devices;
            renderDevices();
        });
    }

    private void renderDevices() {
        deviceListContainer.removeAllViews();
        if (currentDevices == null || currentDevices.isEmpty()) {
            tvScanStatus.setText("暂未发现局域网在线主机（请先在电脑端启动 LanCast 投屏服务）");
            return;
        }
        tvScanStatus.setText("已发现 " + currentDevices.size() + " 台在线电脑（点击直接连接）");

        for (Protocol.DiscoveredDevice d : currentDevices) {
            LinearLayout row = new LinearLayout(this);
            row.setOrientation(LinearLayout.VERTICAL);
            row.setBackground(roundBg(Color.parseColor("#1B2742"), 10, Color.parseColor("#334155")));
            row.setPadding(dp(14), dp(12), dp(14), dp(12));
            LinearLayout.LayoutParams rlp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
            rlp.bottomMargin = dp(8);

            TextView name = new TextView(this);
            name.setText(d.machineName + "  (" + d.ip + ":" + d.port + ")");
            name.setTextColor(Color.parseColor("#F8FAFC"));
            name.setTextSize(15);
            name.setTypeface(null, Typeface.BOLD);
            row.addView(name);

            TextView meta = new TextView(this);
            meta.setText(d.screenWidth + "x" + d.screenHeight + " · " + d.monitorCount + "屏 · "
                + (d.requirePassword ? "需密码" : "免密直连") + " · "
                + (d.audioEnabled ? "支持音频" : "无音频"));
            meta.setTextColor(Color.parseColor("#94A3B8"));
            meta.setTextSize(12);
            meta.setPadding(0, dp(4), 0, 0);
            row.addView(meta);

            row.setOnClickListener(v -> onDeviceTapped(d));
            deviceListContainer.addView(row, rlp);
        }
    }

    private void onDeviceTapped(Protocol.DiscoveredDevice d) {
        etIp.setText(d.ip);
        etPort.setText(String.valueOf(d.port));
        String curPwd = etPassword.getText().toString();
        if (!d.requirePassword || !curPwd.isEmpty()) {
            startConnect(d.ip, String.valueOf(d.port), curPwd);
            return;
        }

        // Prompt for password cleanly
        EditText pwdInput = createInput("请输入电脑端显示的访问密码", InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_PASSWORD);
        LinearLayout wrap = new LinearLayout(this);
        wrap.setPadding(dp(20), dp(12), dp(20), dp(4));
        wrap.addView(pwdInput, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MATCH_PARENT, dp(44)));

        new AlertDialog.Builder(this)
            .setTitle("连接到 " + d.machineName)
            .setView(wrap)
            .setPositiveButton("连接", (dialog, which) -> {
                String p = pwdInput.getText().toString();
                etPassword.setText(p);
                startConnect(d.ip, String.valueOf(d.port), p);
            })
            .setNegativeButton("取消", null)
            .show();
    }
}
