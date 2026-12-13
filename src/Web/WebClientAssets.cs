using System;

namespace LanCast.Web
{
    public static class WebClientAssets
    {
        public static string GetManifestJson()
        {
            return @"{
  ""name"": ""LanCast 局域网远程桌面"",
  ""short_name"": ""LanCast"",
  ""start_url"": ""/"",
  ""display"": ""standalone"",
  ""orientation"": ""any"",
  ""background_color"": ""#0b1120"",
  ""theme_color"": ""#0b1120"",
  ""icons"": [
    {
      ""src"": ""/icon.svg"",
      ""sizes"": ""any"",
      ""type"": ""image/svg+xml"",
      ""purpose"": ""any maskable""
    }
  ]
}";
        }

        public static string GetAppIconSvg()
        {
            return @"<svg xmlns=""http://www.w3.org/2000/svg"" viewBox=""0 0 128 128"">
  <defs>
    <linearGradient id=""g"" x1=""0"" y1=""0"" x2=""1"" y2=""1"">
      <stop offset=""0%"" stop-color=""#3b82f6""/>
      <stop offset=""100%"" stop-color=""#06b6d4""/>
    </linearGradient>
  </defs>
  <rect width=""128"" height=""128"" rx=""28"" fill=""#0b1120""/>
  <rect x=""16"" y=""24"" width=""96"" height=""64"" rx=""10"" fill=""url(#g)""/>
  <rect x=""24"" y=""32"" width=""80"" height=""48"" rx=""4"" fill=""#0f172a""/>
  <path d=""M46 102h36M64 88v14"" stroke=""#93c5fd"" stroke-width=""8"" stroke-linecap=""round""/>
  <path d=""M36 68a14 14 0 0 1 14 14M36 56a26 26 0 0 1 26 26"" fill=""none"" stroke=""#38bdf8"" stroke-width=""6"" stroke-linecap=""round""/>
  <circle cx=""36"" cy=""80"" r=""4"" fill=""#38bdf8""/>
</svg>";
        }

        public static string GetIndexHtml()
        {
            return @"<!DOCTYPE html>
<html lang=""zh-CN"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no, viewport-fit=cover"">
<meta name=""theme-color"" content=""#0b1120"">
<meta name=""apple-mobile-web-app-capable"" content=""yes"">
<meta name=""apple-mobile-web-app-status-bar-style"" content=""black-translucent"">
<meta name=""apple-mobile-web-app-title"" content=""LanCast"">
<link rel=""manifest"" href=""/manifest.json"">
<link rel=""icon"" type=""image/svg+xml"" href=""/icon.svg"">
<link rel=""apple-touch-icon"" href=""/icon.svg"">
<title>LanCast 局域网投屏与远程控制</title>
<style>
  :root {
    --bg: #0b1120;
    --panel: #131c31;
    --panel2: #1b2742;
    --border: #263554;
    --text: #e2e8f0;
    --muted: #94a3b8;
    --accent: #3b82f6;
    --accent-hover: #2563eb;
    --green: #10b981;
    --amber: #f59e0b;
    --red: #ef4444;
  }
  * { box-sizing: border-box; margin: 0; padding: 0; -webkit-tap-highlight-color: transparent; }
  html, body {
    width: 100%; height: 100%; height: 100dvh; overflow: hidden;
    background: var(--bg); color: var(--text);
    font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', 'PingFang SC', 'Microsoft YaHei', system-ui, sans-serif;
    user-select: none; -webkit-user-select: none; overscroll-behavior: none;
  }
  .hidden { display: none !important; }

  /* Login Overlay */
  #loginView {
    position: fixed; inset: 0; display: flex; align-items: center; justify-content: center;
    background: radial-gradient(circle at top right, #1e3a8a33, transparent 50%), var(--bg);
    z-index: 50; padding: 16px;
  }
  .card {
    width: 100%; max-width: 420px; background: var(--panel);
    border: 1px solid var(--border); border-radius: 16px; padding: 26px;
    box-shadow: 0 24px 60px rgba(0,0,0,.55);
  }
  .logo { display: flex; align-items: center; gap: 12px; margin-bottom: 16px; }
  .logo-badge {
    width: 44px; height: 44px; border-radius: 12px;
    background: linear-gradient(135deg, #3b82f6, #06b6d4);
    display: flex; align-items: center; justify-content: center;
    font-weight: 800; font-size: 18px; color: #fff; flex-shrink: 0;
  }
  .logo h1 { font-size: 19px; font-weight: 700; }
  .logo p { font-size: 12px; color: var(--muted); margin-top: 2px; }
  .host-meta {
    background: var(--panel2); border: 1px solid var(--border); border-radius: 10px;
    padding: 11px 13px; margin-bottom: 16px; font-size: 13px; line-height: 1.7;
  }
  .host-meta b { color: #93c5fd; }
  .field { margin-bottom: 13px; }
  .field label { display: block; font-size: 12px; color: var(--muted); margin-bottom: 5px; }
  .field input {
    width: 100%; padding: 11px 12px; border-radius: 8px;
    border: 1px solid var(--border); background: #0f172a; color: var(--text);
    font-size: 15px; outline: none; user-select: text; -webkit-user-select: text;
  }
  .field input:focus { border-color: var(--accent); }
  .btn {
    display: inline-flex; align-items: center; justify-content: center; gap: 6px;
    padding: 9px 14px; border-radius: 8px; border: 1px solid transparent;
    background: var(--accent); color: #fff; font-size: 13px; font-weight: 600;
    cursor: pointer; transition: .15s; white-space: nowrap;
  }
  .btn:hover { background: var(--accent-hover); }
  .btn:active { transform: scale(.97); }
  .btn-secondary { background: var(--panel2); border-color: var(--border); color: var(--text); }
  .btn-secondary:hover { background: #263659; }
  .btn-danger { background: #dc2626; }
  .btn-success { background: #059669; }
  .btn-active { background: #1d4ed8; border-color: #60a5fa; color: #fff; }
  .btn-sm { padding: 5px 10px; font-size: 12px; border-radius: 6px; }
  .btn-full { width: 100%; padding: 12px; font-size: 15px; }
  .error-msg {
    margin-top: 12px; padding: 9px 12px; border-radius: 8px;
    background: #7f1d1d55; border: 1px solid #ef444488; color: #fecaca; font-size: 13px;
  }
  .pwa-tip {
    margin-top: 12px; font-size: 11px; color: var(--muted); text-align: center; line-height: 1.5;
  }

  /* Workspace */
  #viewerView { display: flex; flex-direction: column; width: 100%; height: 100%; position: relative; }
  #toolbar {
    display: flex; align-items: center; gap: 8px; flex-wrap: wrap;
    padding: 8px 12px; background: var(--panel); border-bottom: 1px solid var(--border);
    z-index: 20; font-size: 12px;
  }
  body.is-mobile #toolbar { display: none !important; }
  .tb-group {
    display: flex; align-items: center; gap: 6px;
    padding-right: 8px; border-right: 1px solid var(--border);
  }
  .tb-group:last-child { border-right: none; margin-left: auto; padding-right: 0; }
  .badge {
    padding: 3px 8px; border-radius: 999px; font-size: 11px; font-weight: 600;
    background: #1e293b; border: 1px solid var(--border);
  }
  .badge.ctrl { background: #064e3b; border-color: #10b981; color: #6ee7b7; }
  .badge.view { background: #78350f; border-color: #f59e0b; color: #fde68a; }
  select {
    background: #0f172a; color: var(--text); border: 1px solid var(--border);
    border-radius: 6px; padding: 5px 8px; font-size: 12px; outline: none;
  }
  .slider-wrap { display: flex; align-items: center; gap: 4px; color: var(--muted); }
  .slider-wrap input[type=range] { width: 68px; accent-color: var(--accent); }
  .stats-pill {
    font-family: Consolas, monospace; font-size: 11px; color: #93c5fd;
    background: #0f172a; border: 1px solid var(--border); padding: 4px 8px; border-radius: 6px;
  }

  /* Canvas Stage */
  #stage {
    flex: 1; position: relative; overflow: hidden; background: #020617;
    display: flex; align-items: center; justify-content: center; touch-action: none;
  }
  #screenCanvas {
    max-width: 100%; max-height: 100%; display: block;
    cursor: default; outline: none; touch-action: none;
    transform-origin: center center; will-change: transform;
  }
  #mobileHud {
    display: none; position: fixed; top: calc(8px + env(safe-area-inset-top)); left: 10px;
    z-index: 25; pointer-events: none;
    background: rgba(15,23,42,.68); backdrop-filter: blur(6px);
    border: 1px solid rgba(148,163,184,.22); border-radius: 999px;
    padding: 3px 10px; font-size: 11px; color: #cbd5e1; font-family: Consolas, monospace;
  }
  body.is-mobile #mobileHud { display: block; }

  /* Mobile Floating Control Ball (FAB) */
  #mobileFab {
    display: none; position: fixed; right: 14px; top: 44%;
    width: 46px; height: 46px; border-radius: 50%; z-index: 40;
    background: rgba(37, 99, 235, 0.84); backdrop-filter: blur(8px);
    border: 2px solid rgba(147, 197, 253, 0.7); color: #fff;
    box-shadow: 0 8px 24px rgba(0,0,0,.5);
    align-items: center; justify-content: center; font-size: 20px; touch-action: none;
  }
  body.is-mobile #mobileFab { display: flex; }

  /* Mobile Bottom Quick Dock */
  #mobileDock {
    display: none; position: fixed; left: 8px; right: 8px;
    bottom: calc(8px + env(safe-area-inset-bottom)); z-index: 35;
    background: rgba(19, 28, 49, 0.9); backdrop-filter: blur(10px);
    border: 1px solid var(--border); border-radius: 14px; padding: 6px;
    box-shadow: 0 10px 30px rgba(0,0,0,.55);
    gap: 5px; align-items: center; justify-content: space-between;
  }
  body.is-mobile #mobileDock.visible { display: flex; }
  .dock-btn {
    flex: 1; min-width: 0; padding: 8px 4px; border-radius: 9px;
    background: var(--panel2); border: 1px solid var(--border); color: var(--text);
    font-size: 12px; font-weight: 600; text-align: center; white-space: nowrap;
  }
  .dock-btn.active { background: #1d4ed8; border-color: #60a5fa; color: #fff; }
  .dock-btn.drag-on { background: #059669; border-color: #34d399; color: #fff; }

  /* Mobile Native IME Input + Virtual Function Keys Bar */
  #mobileKeyBar {
    display: none; position: fixed; left: 0; right: 0; bottom: 0; z-index: 45;
    background: rgba(15, 23, 42, 0.96); backdrop-filter: blur(12px);
    border-top: 1px solid var(--border);
    padding: 8px 8px calc(8px + env(safe-area-inset-bottom));
  }
  #mobileKeyBar.visible { display: block; }
  .ime-row { display: flex; gap: 6px; margin-bottom: 8px; }
  .ime-row input {
    flex: 1; padding: 9px 11px; border-radius: 8px; font-size: 14px;
    background: #020617; color: #fff; border: 1px solid var(--border);
    outline: none; user-select: text; -webkit-user-select: text;
  }
  .vkey-row {
    display: flex; gap: 5px; overflow-x: auto; padding-bottom: 4px;
    scrollbar-width: none;
  }
  .vkey-row::-webkit-scrollbar { display: none; }
  .vkey {
    flex: 0 0 auto; min-width: 42px; padding: 8px 10px; border-radius: 7px;
    background: var(--panel2); border: 1px solid var(--border); color: var(--text);
    font-size: 12px; font-weight: 600; text-align: center;
  }
  .vkey.latched { background: #2563eb; border-color: #93c5fd; color: #fff; }

  /* Mobile Bottom Sheet Menu */
  .sheet-backdrop {
    position: fixed; inset: 0; background: rgba(2,6,23,.68);
    display: flex; align-items: flex-end; justify-content: center; z-index: 65;
  }
  .sheet {
    width: 100%; max-width: 520px; max-height: 82dvh; overflow-y: auto;
    background: var(--panel); border-top: 1px solid var(--border);
    border-radius: 18px 18px 0 0; padding: 16px 16px calc(18px + env(safe-area-inset-bottom));
  }
  .sheet-title {
    display: flex; align-items: center; justify-content: space-between;
    font-size: 15px; font-weight: 700; margin-bottom: 14px;
  }
  .sheet-grid { display: grid; grid-template-columns: repeat(3, 1fr); gap: 8px; margin-bottom: 14px; }
  .sheet-row {
    display: flex; align-items: center; justify-content: space-between; gap: 10px;
    padding: 9px 0; border-top: 1px solid #1e293b; font-size: 13px;
  }
  .gesture-guide {
    background: #0f172a; border: 1px solid var(--border); border-radius: 10px;
    padding: 10px 12px; font-size: 12px; color: var(--muted); line-height: 1.65; margin-bottom: 12px;
  }
  .gesture-guide b { color: #93c5fd; }

  /* Modals */
  .modal-backdrop {
    position: fixed; inset: 0; background: rgba(2,6,23,.72);
    display: flex; align-items: center; justify-content: center; z-index: 70; padding: 14px;
  }
  .modal {
    width: 100%; max-width: 560px; max-height: 85dvh; display: flex; flex-direction: column;
    background: var(--panel); border: 1px solid var(--border); border-radius: 14px;
    overflow: hidden; box-shadow: 0 24px 60px rgba(0,0,0,.6);
  }
  .modal-head {
    display: flex; align-items: center; justify-content: space-between;
    padding: 13px 16px; border-bottom: 1px solid var(--border); font-weight: 700;
  }
  .modal-body { padding: 14px 16px; overflow-y: auto; flex: 1; }
  textarea {
    width: 100%; min-height: 110px; background: #0f172a; color: var(--text);
    border: 1px solid var(--border); border-radius: 8px; padding: 10px;
    font-family: inherit; font-size: 14px; resize: vertical; user-select: text; -webkit-user-select: text;
  }
  .drop-zone {
    border: 2px dashed #3b82f688; border-radius: 10px; padding: 18px; text-align: center;
    background: #0f172a88; color: var(--muted); cursor: pointer; margin-bottom: 14px;
  }
  .drop-zone.drag { background: #1d4ed833; border-color: #60a5fa; color: #fff; }
  .file-row {
    display: flex; align-items: center; justify-content: space-between; gap: 8px;
    padding: 9px 6px; border-bottom: 1px solid #1e293b; font-size: 13px;
  }
  .file-name { flex: 1; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .file-meta { font-size: 11px; color: var(--muted); white-space: nowrap; }
  .progress-bar { height: 6px; border-radius: 4px; background: #1e293b; overflow: hidden; margin: 8px 0 12px; }
  .progress-fill { height: 100%; width: 0%; background: var(--accent); transition: width .1s; }
  .toast {
    position: fixed; top: calc(14px + env(safe-area-inset-top)); left: 50%; transform: translateX(-50%);
    z-index: 90; background: rgba(30,41,59,.95); border: 1px solid var(--accent); color: #fff;
    padding: 8px 16px; border-radius: 999px; font-size: 12px; white-space: nowrap;
    box-shadow: 0 10px 30px rgba(0,0,0,.45);
  }
</style>
</head>
<body>

<div id=""loginView"">
  <div class=""card"">
    <div class=""logo"">
      <div class=""logo-badge"">LC</div>
      <div>
        <h1>LanCast 局域网远程桌面</h1>
        <p>电脑 / 手机全端支持 · 超低延迟投屏与远程操控</p>
      </div>
    </div>
    <div class=""host-meta"" id=""hostMeta"">正在获取主机信息...</div>
    <div id=""loginForm"">
      <div class=""field"">
        <label>我的设备名称</label>
        <input id=""clientNameInput"" type=""text"" placeholder=""例如: iPhone / Android 手机"" value=""浏览器客户端"">
      </div>
      <div class=""field"" id=""passwordField"">
        <label>连接访问密码</label>
        <input id=""passwordInput"" type=""password"" placeholder=""请输入主机显示的访问密码"" autocomplete=""off"">
      </div>
      <button class=""btn btn-full"" id=""connectBtn"">连接并开始投屏</button>
      <div id=""loginError"" class=""error-msg hidden""></div>
      <div class=""pwa-tip"">📱 手机用户可通过浏览器菜单「添加到主屏幕」，像原生 App 一样全屏运行</div>
    </div>
  </div>
</div>

<div id=""viewerView"" class=""hidden"">
  <!-- Desktop Toolbar -->
  <div id=""toolbar"">
    <div class=""tb-group"">
      <strong id=""hostTitle"" style=""color:#93c5fd;"">Host</strong>
      <span id=""permBadge"" class=""badge view"">仅观看</span>
    </div>
    <div class=""tb-group"">
      <select id=""monitorSelect"" title=""切换显示器""></select>
      <select id=""scaleSelect"" title=""画面缩放比例"">
        <option value=""100"">100% 原画</option>
        <option value=""75"">75% 流畅</option>
        <option value=""50"">50% 省流</option>
      </select>
      <div class=""slider-wrap"">
        <span>画质</span>
        <input id=""qualitySlider"" type=""range"" min=""20"" max=""95"" value=""85"">
        <span id=""qualityVal"">85</span>
      </div>
      <div class=""slider-wrap"">
        <span>帧率</span>
        <input id=""fpsSlider"" type=""range"" min=""5"" max=""60"" value=""45"">
        <span id=""fpsVal"">45</span>
      </div>
    </div>
    <div class=""tb-group"">
      <button class=""btn btn-secondary btn-sm"" id=""audioBtn"">🔊 音频: 开</button>
      <select id=""shortcutSelect"" title=""发送组合键"">
        <option value="""">⚡ 快捷键...</option>
        <option value=""win"">Win 开始菜单</option>
        <option value=""win_d"">Win + D 显示桌面</option>
        <option value=""win_e"">Win + E 资源管理器</option>
        <option value=""alt_tab"">Alt + Tab 切换窗口</option>
        <option value=""alt_f4"">Alt + F4 关闭窗口</option>
        <option value=""ctrl_shift_esc"">Ctrl+Shift+Esc 任务管理器</option>
        <option value=""ctrl_c"">Ctrl + C 复制</option>
        <option value=""ctrl_v"">Ctrl + V 粘贴</option>
        <option value=""print_screen"">PrintScreen 截屏</option>
        <option value=""lock"">🔒 锁定主机屏幕</option>
      </select>
      <button class=""btn btn-secondary btn-sm"" id=""clipBtn"">📋 剪贴板</button>
      <button class=""btn btn-secondary btn-sm"" id=""fileBtn"">📁 文件</button>
      <button class=""btn btn-secondary btn-sm"" id=""switchToMobileBtn"">📱 触控界面</button>
    </div>
    <div class=""tb-group"">
      <span class=""stats-pill"" id=""statsPill"">0 FPS | -- ms | 0 KB/s</span>
      <button class=""btn btn-secondary btn-sm"" id=""fsBtn"">⛶ 全屏</button>
      <button class=""btn btn-danger btn-sm"" id=""disconnectBtn"">断开</button>
    </div>
  </div>

  <!-- Stage -->
  <div id=""stage"">
    <canvas id=""screenCanvas"" tabindex=""0""></canvas>
  </div>

  <!-- Mobile Minimal HUD -->
  <div id=""mobileHud"">触控板 · 0 FPS</div>

  <!-- Mobile Draggable FAB -->
  <div id=""mobileFab"" title=""展开手机控制菜单"">☰</div>

  <!-- Mobile Quick Action Dock -->
  <div id=""mobileDock"" class=""visible"">
    <button class=""dock-btn active"" id=""mModeBtn"">🖱️ 触控板</button>
    <button class=""dock-btn"" id=""mLeftBtn"">左键</button>
    <button class=""dock-btn"" id=""mRightBtn"">右键</button>
    <button class=""dock-btn"" id=""mKeyBtn"">⌨️ 键盘</button>
    <button class=""dock-btn"" id=""mZoomBtn"">🔍 1.0x</button>
    <button class=""dock-btn"" id=""mMenuBtn"">⚙️ 更多</button>
  </div>

  <!-- Mobile IME & Virtual Function Keys Bar -->
  <div id=""mobileKeyBar"">
    <div class=""ime-row"">
      <input id=""mImeInput"" type=""text"" placeholder=""输入中/英文，点发送直接键入电脑光标处..."">
      <button class=""btn btn-success btn-sm"" id=""mImeSendBtn"">发送</button>
      <button class=""btn btn-secondary btn-sm"" id=""mImeCloseBtn"">收起</button>
    </div>
    <div class=""vkey-row"" id=""mVkeyRow"">
      <button class=""vkey"" data-mod=""17"">Ctrl</button>
      <button class=""vkey"" data-mod=""18"">Alt</button>
      <button class=""vkey"" data-mod=""16"">Shift</button>
      <button class=""vkey"" data-mod=""91"">Win</button>
      <button class=""vkey"" data-vk=""27"">Esc</button>
      <button class=""vkey"" data-vk=""9"">Tab</button>
      <button class=""vkey"" data-vk=""8"">退格</button>
      <button class=""vkey"" data-vk=""13"">回车</button>
      <button class=""vkey"" data-vk=""32"">空格</button>
      <button class=""vkey"" data-vk=""37"">←</button>
      <button class=""vkey"" data-vk=""38"">↑</button>
      <button class=""vkey"" data-vk=""40"">↓</button>
      <button class=""vkey"" data-vk=""39"">→</button>
      <button class=""vkey"" data-vk=""46"">Del</button>
      <button class=""vkey"" data-vk=""36"">Home</button>
      <button class=""vkey"" data-vk=""35"">End</button>
      <button class=""vkey"" data-vk=""33"">PgUp</button>
      <button class=""vkey"" data-vk=""34"">PgDn</button>
      <button class=""vkey"" data-sc=""ctrl_c"">复制</button>
      <button class=""vkey"" data-sc=""ctrl_v"">粘贴</button>
      <button class=""vkey"" data-sc=""alt_tab"">切窗口</button>
      <button class=""vkey"" data-sc=""win_d"">桌面</button>
    </div>
  </div>
</div>

<!-- Mobile Bottom Sheet Menu -->
<div id=""mobileSheet"" class=""sheet-backdrop hidden"">
  <div class=""sheet"">
    <div class=""sheet-title"">
      <span>📱 手机远程控制面板 (<span id=""mHostName"">Host</span>)</span>
      <button class=""btn btn-secondary btn-sm"" onclick=""closeModals()"">关闭</button>
    </div>
    <div class=""gesture-guide"">
      <b>触控板手势：</b>单指滑动移光标 · 轻点左键 · <b>双击按住拖拽</b> · 双指轻点右键 · 双指上下滚轮 · 双指捏合放大(1x–4x)<br>
      <b>直触手势：</b>点哪控哪 · 长按弹出右键 · 双指捏合放大与平移
    </div>
    <div class=""sheet-grid"">
      <button class=""btn btn-secondary btn-sm"" id=""msModeBtn"">🖱️ 触控板模式</button>
      <button class=""btn btn-secondary btn-sm"" id=""msDockBtn"">底栏: 显示</button>
      <button class=""btn btn-secondary btn-sm"" id=""msAudioBtn"">🔊 音频: 开</button>
      <button class=""btn btn-secondary btn-sm"" id=""msClipBtn"">📋 剪贴板</button>
      <button class=""btn btn-secondary btn-sm"" id=""msFileBtn"">📁 传文件/照片</button>
      <button class=""btn btn-secondary btn-sm"" id=""msFsBtn"">⛶ 全屏/横屏</button>
      <button class=""btn btn-secondary btn-sm"" data-sc=""win"">⊞ Win菜单</button>
      <button class=""btn btn-secondary btn-sm"" data-sc=""ctrl_shift_esc"">任务管理器</button>
      <button class=""btn btn-secondary btn-sm"" id=""msDesktopUiBtn"">🖥️ 桌面栏</button>
    </div>
    <div class=""sheet-row"">
      <span>切换显示器</span>
      <select id=""mMonitorSelect""></select>
    </div>
    <div class=""sheet-row"">
      <span>画面分辨率缩放</span>
      <select id=""mScaleSelect"">
        <option value=""100"">100% 原画（推荐超清）</option>
        <option value=""75"">75% 流畅</option>
        <option value=""50"">50% 弱网省流</option>
      </select>
    </div>
    <div class=""sheet-row"">
      <span>画质 (<b id=""mQualityVal"">85</b>)</span>
      <input id=""mQualitySlider"" type=""range"" min=""20"" max=""95"" value=""85"" style=""width:160px; accent-color:var(--accent);"">
    </div>
    <div class=""sheet-row"">
      <span>帧率 (<b id=""mFpsVal"">45</b> FPS)</span>
      <input id=""mFpsSlider"" type=""range"" min=""5"" max=""60"" value=""45"" style=""width:160px; accent-color:var(--accent);"">
    </div>
    <div class=""sheet-row"">
      <span>触控板灵敏度 (<b id=""mSensVal"">1.4</b>x)</span>
      <input id=""mSensSlider"" type=""range"" min=""6"" max=""30"" value=""14"" style=""width:160px; accent-color:var(--accent);"">
    </div>
    <div style=""margin-top:14px; display:flex; gap:10px;"">
      <button class=""btn btn-secondary"" style=""flex:1"" id=""msResetZoomBtn"">重置缩放 (1x)</button>
      <button class=""btn btn-danger"" style=""flex:1"" id=""msDisconnectBtn"">断开连接</button>
    </div>
  </div>
</div>

<!-- Clipboard Modal -->
<div id=""clipModal"" class=""modal-backdrop hidden"">
  <div class=""modal"">
    <div class=""modal-head"">
      <span>📋 剪贴板同步 &amp; 文本直输</span>
      <button class=""btn btn-secondary btn-sm"" onclick=""closeModals()"">关闭</button>
    </div>
    <div class=""modal-body"">
      <textarea id=""clipTextarea"" placeholder=""在此输入或粘贴文本...""></textarea>
      <div style=""display:flex; gap:8px; flex-wrap:wrap; margin-top:12px;"">
        <button class=""btn btn-sm"" id=""sendClipBtn"">发到主机剪贴板</button>
        <button class=""btn btn-success btn-sm"" id=""typeTextBtn"">直接键入光标处</button>
        <button class=""btn btn-secondary btn-sm"" id=""getClipBtn"">拉取主机剪贴板</button>
        <button class=""btn btn-secondary btn-sm"" id=""copyLocalBtn"">复制到本机</button>
      </div>
    </div>
  </div>
</div>

<!-- File Transfer Modal -->
<div id=""fileModal"" class=""modal-backdrop hidden"">
  <div class=""modal"">
    <div class=""modal-head"">
      <span>📁 局域网文件/相册传输</span>
      <div style=""display:flex; gap:6px;"">
        <button class=""btn btn-secondary btn-sm"" id=""refreshFilesBtn"">刷新</button>
        <button class=""btn btn-secondary btn-sm"" onclick=""closeModals()"">关闭</button>
      </div>
    </div>
    <div class=""modal-body"">
      <div id=""dropZone"" class=""drop-zone"">
        点击选择<b>手机照片 / 文件</b>（或电脑端拖拽）上传至主机共享目录
        <input id=""fileInput"" type=""file"" multiple class=""hidden"">
      </div>
      <div id=""uploadStatus"" class=""hidden"" style=""font-size:12px; color:#93c5fd;""></div>
      <div id=""uploadProgressWrap"" class=""progress-bar hidden"">
        <div id=""uploadProgressFill"" class=""progress-fill""></div>
      </div>
      <div id=""fileList""></div>
    </div>
  </div>
</div>

<div id=""toast"" class=""toast hidden""></div>

<script>
(function() {
  var ws = null;
  var token = '';
  var canControl = false;
  var audioOn = true;
  var audioCtx = null;
  var nextAudioTime = 0;
  var frameCount = 0;
  var bytesReceived = 0;
  var lastStatsTime = performance.now();
  var lastRtt = -1;
  var screenW = 0, screenH = 0;
  var pingTimer = null;
  var rendering = false;
  var pendingBlob = null;
  var lastMoveSent = 0;
  var pendingMove = null;
  var moveFlushTimer = null;

  // Mobile state
  var isTouchDevice = ('ontouchstart' in window) || (navigator.maxTouchPoints > 0);
  var isMobileUi = isTouchDevice || window.innerWidth <= 900;
  var touchMode = 'trackpad'; // 'trackpad' | 'direct'
  var trackpadSens = 1.4;
  var curX = 0.5, curY = 0.5;
  var zoom = 1.0, panX = 0, panY = 0;
  var dockVisible = true;
  var latchedMods = {};

  // Reusable zero-GC binary buffers for ultra-low-latency mouse & key input
  var binMoveBuf = new Uint8Array(5);
  var binMouseEvtBuf = new Uint8Array(9);
  var binKeyBuf = new Uint8Array(4);

  var stage = document.getElementById('stage');
  var canvas = document.getElementById('screenCanvas');
  var ctx = canvas.getContext('2d', { alpha: false, desynchronized: true }) || canvas.getContext('2d');
  if (ctx) ctx.imageSmoothingQuality = 'high';
  var renderChain = Promise.resolve();

  function detectDeviceName() {
    var ua = navigator.userAgent || '';
    if (/iPhone/i.test(ua)) return 'iPhone';
    if (/iPad/i.test(ua)) return 'iPad';
    if (/Android/i.test(ua)) return 'Android 手机';
    if (isTouchDevice) return '移动设备';
    return '浏览器客户端';
  }
  document.getElementById('clientNameInput').value = detectDeviceName();

  function applyUiMode(mobile) {
    isMobileUi = mobile;
    document.body.classList.toggle('is-mobile', mobile);
  }
  applyUiMode(isMobileUi);

  // Toast helper
  var toastTimer = null;
  function showToast(msg) {
    var el = document.getElementById('toast');
    el.textContent = msg;
    el.classList.remove('hidden');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(function() { el.classList.add('hidden'); }, 2200);
  }

  window.closeModals = function() {
    document.getElementById('clipModal').classList.add('hidden');
    document.getElementById('fileModal').classList.add('hidden');
    document.getElementById('mobileSheet').classList.add('hidden');
    if (!isMobileUi) canvas.focus();
  };

  function esc(s) {
    return String(s || '').replace(/[&<>""]/g, function(c) {
      return ({'&':'&amp;','<':'&lt;','>':'&gt;','""':'&quot;'})[c];
    });
  }

  function showError(msg) {
    var el = document.getElementById('loginError');
    el.textContent = msg;
    el.classList.remove('hidden');
  }

  // Parse QR auto-fill PIN (?pin=...) and clean URL bar
  var urlParams = new URLSearchParams(location.search);
  var autoPin = urlParams.get('pin');
  if (autoPin) {
    document.getElementById('passwordInput').value = autoPin;
    try { history.replaceState(null, '', location.pathname); } catch (e) {}
  }

  // Load host info on startup
  fetch('/api/info').then(function(r) { return r.json(); }).then(function(info) {
    var html = '主机名称: <b>' + esc(info.machineName) + '</b><br>' +
      '显示器数量: <b>' + (info.monitors ? info.monitors.length : 1) + '</b> · ' +
      '音频: <b>' + (info.audioEnabled ? '支持' : '关闭') + '</b> · ' +
      '文件传输: <b>' + (info.fileTransferEnabled ? '开启' : '关闭') + '</b><br>' +
      '安全策略: <b>' + (info.requirePassword ? '需密码认证' : '免密直连') + '</b>';
    document.getElementById('hostMeta').innerHTML = html;
    if (!info.requirePassword) {
      document.getElementById('passwordField').classList.add('hidden');
    }
    // QR scan auto-connect when PIN is provided (or password disabled with QR)
    if (autoPin || (!info.requirePassword && location.search.indexOf('auto=1') >= 0)) {
      startConnect();
    }
  }).catch(function() {
    document.getElementById('hostMeta').textContent = '无法读取主机状态，请检查是否与电脑在同一 Wi-Fi 局域网。';
  });

  document.getElementById('connectBtn').onclick = startConnect;
  document.getElementById('passwordInput').onkeydown = function(e) {
    if (e.key === 'Enter') startConnect();
  };

  function startConnect() {
    document.getElementById('loginError').classList.add('hidden');
    var proto = location.protocol === 'https:' ? 'wss://' : 'ws://';
    ws = new WebSocket(proto + location.host + '/ws');
    ws.binaryType = 'arraybuffer';

    ws.onopen = function() {
      sendJson({
        type: 'auth',
        password: document.getElementById('passwordInput').value,
        clientName: document.getElementById('clientNameInput').value || detectDeviceName(),
        clientType: isMobileUi ? 'mobile' : 'web',
        supportsDelta: true
      });
    };

    ws.onmessage = function(ev) {
      if (ev.data instanceof ArrayBuffer) {
        handleBinary(ev.data);
      } else {
        handleText(ev.data);
      }
    };

    ws.onclose = function() {
      clearInterval(pingTimer);
      if (!document.getElementById('viewerView').classList.contains('hidden')) {
        document.getElementById('viewerView').classList.add('hidden');
        document.getElementById('loginView').classList.remove('hidden');
        document.getElementById('loginForm').classList.remove('hidden');
        showError('与远程主机的连接已断开');
      }
    };

    ws.onerror = function() {
      showError('WebSocket 连接失败，请检查局域网连通性');
    };
  }

  function sendJson(obj) {
    if (ws && ws.readyState === 1) ws.send(JSON.stringify(obj));
  }

  function handleText(raw) {
    var msg;
    try { msg = JSON.parse(raw); } catch (e) { return; }

    if (msg.type === 'auth_result') {
      if (!msg.ok) {
        document.getElementById('loginForm').classList.remove('hidden');
        showError(msg.error || '认证失败');
        try { ws.close(); } catch (e) {}
        return;
      }
      token = msg.token || '';
      canControl = !!msg.canControl;
      document.getElementById('hostTitle').textContent = msg.machineName || location.hostname;
      document.getElementById('mHostName').textContent = msg.machineName || location.hostname;
      updatePermBadge();
      populateMonitors(msg.monitors || [], msg.settings ? msg.settings.monitorIndex : 0);
      if (msg.settings) {
        var q = Math.max(85, msg.settings.quality || 85);
        var fps = isMobileUi ? 45 : (msg.settings.fps || 30);
        var sc = 100;
        syncSettingInputs(q, fps, sc);
        audioOn = !!msg.audioEnabled && !!msg.settings.audio;
        updateAudioBtn();
        pushSettings();
      }
      document.getElementById('loginView').classList.add('hidden');
      document.getElementById('viewerView').classList.remove('hidden');
      if (!isMobileUi) canvas.focus();
      initAudio();

      clearInterval(pingTimer);
      pingTimer = setInterval(function() {
        sendJson({ type: 'ping', t: Date.now() });
      }, 2000);
    } else if (msg.type === 'pong') {
      if (msg.t) lastRtt = Math.max(0, Date.now() - msg.t);
    } else if (msg.type === 'permission') {
      canControl = !!msg.canControl;
      updatePermBadge();
      showToast(canControl ? '已授予远程控制权限' : '已切换为仅观看模式');
    } else if (msg.type === 'monitors') {
      populateMonitors(msg.monitors || [], parseInt(document.getElementById('monitorSelect').value, 10) || 0);
    } else if (msg.type === 'clipboard') {
      document.getElementById('clipTextarea').value = msg.text || '';
      showToast('已收到主机剪贴板');
    } else if (msg.type === 'file_list_changed') {
      if (!document.getElementById('fileModal').classList.contains('hidden')) loadFileList();
    } else if (msg.type === 'kicked') {
      showToast(msg.reason || '已被主机断开');
      try { ws.close(); } catch (e) {}
    }
  }

  function updatePermBadge() {
    var el = document.getElementById('permBadge');
    el.textContent = canControl ? '完全控制' : '仅观看';
    el.className = 'badge ' + (canControl ? 'ctrl' : 'view');
  }

  function populateMonitors(monitors, selected) {
    ['monitorSelect', 'mMonitorSelect'].forEach(function(id) {
      var sel = document.getElementById(id);
      sel.innerHTML = '';
      monitors.forEach(function(m) {
        var opt = document.createElement('option');
        opt.value = m.index;
        opt.textContent = m.name;
        if (m.index === selected) opt.selected = true;
        sel.appendChild(opt);
      });
    });
  }

  function syncSettingInputs(q, fps, sc) {
    document.getElementById('qualitySlider').value = q;
    document.getElementById('qualityVal').textContent = q;
    document.getElementById('mQualitySlider').value = q;
    document.getElementById('mQualityVal').textContent = q;
    document.getElementById('fpsSlider').value = fps;
    document.getElementById('fpsVal').textContent = fps;
    document.getElementById('mFpsSlider').value = fps;
    document.getElementById('mFpsVal').textContent = fps;
    document.getElementById('scaleSelect').value = String(sc);
    document.getElementById('mScaleSelect').value = String(sc);
  }

  // Binary Video & Audio handling
  function handleBinary(buf) {
    var view = new DataView(buf);
    if (buf.byteLength < 2) return;
    var pktType = view.getUint8(0);
    bytesReceived += buf.byteLength;

    if (pktType === 1 && buf.byteLength > 14) {
      screenW = view.getUint16(2, true);
      screenH = view.getUint16(4, true);
      var jpegSlice = new Uint8Array(buf, 14);
      var blob = new Blob([jpegSlice], { type: 'image/jpeg' });
      frameCount++;
      renderFullFrameBlob(blob);
    } else if (pktType === 6 && buf.byteLength > 8) {
      var dw = view.getUint16(2, true);
      var dh = view.getUint16(4, true);
      var cnt = view.getUint16(6, true);
      screenW = dw; screenH = dh;
      var pos = 8;
      var tiles = [];
      for (var ti = 0; ti < cnt && pos + 12 <= buf.byteLength; ti++) {
        var tx = view.getUint16(pos, true);
        var ty = view.getUint16(pos + 2, true);
        var tw = view.getUint16(pos + 4, true);
        var th = view.getUint16(pos + 6, true);
        var jlen = view.getInt32(pos + 8, true);
        pos += 12;
        if (jlen <= 0 || pos + jlen > buf.byteLength) break;
        tiles.push({ x: tx, y: ty, blob: new Blob([new Uint8Array(buf, pos, jlen)], { type: 'image/jpeg' }) });
        pos += jlen;
      }
      if (tiles.length > 0) {
        frameCount++;
        renderDeltaTiles(dw, dh, tiles);
      }
    } else if (pktType === 2 && buf.byteLength > 7) {
      if (!audioOn) return;
      var sampleRate = view.getInt32(1, true);
      var channels = view.getUint8(5);
      playPcm16(buf, 7, sampleRate, channels);
    }
  }

  function decodeBlobToDrawable(blob) {
    if (window.createImageBitmap) {
      return createImageBitmap(blob);
    }
    return new Promise(function(resolve, reject) {
      var url = URL.createObjectURL(blob);
      var img = new Image();
      img.onload = function() { URL.revokeObjectURL(url); resolve(img); };
      img.onerror = function(e) { URL.revokeObjectURL(url); reject(e); };
      img.src = url;
    });
  }

  function renderFullFrameBlob(blob) {
    renderChain = renderChain.then(function() {
      return decodeBlobToDrawable(blob).then(function(bmp) {
        if (canvas.width !== bmp.width || canvas.height !== bmp.height) {
          canvas.width = bmp.width;
          canvas.height = bmp.height;
        }
        ctx.drawImage(bmp, 0, 0);
        if (bmp.close) bmp.close();
      });
    }).catch(function() {});
  }

  function renderDeltaTiles(dw, dh, tiles) {
    renderChain = renderChain.then(function() {
      return Promise.all(tiles.map(function(t) {
        return decodeBlobToDrawable(t.blob).then(function(bmp) { return { x: t.x, y: t.y, bmp: bmp }; });
      })).then(function(decoded) {
        if (canvas.width !== dw || canvas.height !== dh) {
          canvas.width = dw;
          canvas.height = dh;
        }
        for (var i = 0; i < decoded.length; i++) {
          ctx.drawImage(decoded[i].bmp, decoded[i].x, decoded[i].y);
          if (decoded[i].bmp.close) decoded[i].bmp.close();
        }
      });
    }).catch(function() {});
  }

  // Stats ticker
  setInterval(function() {
    var now = performance.now();
    var dt = (now - lastStatsTime) / 1000;
    if (dt >= 0.9) {
      var fps = Math.round(frameCount / dt);
      var kbps = Math.round((bytesReceived / 1024) / dt);
      var rttStr = lastRtt >= 0 ? (lastRtt + 'ms') : '--';
      var resStr = screenW > 0 ? (' | ' + screenW + 'x' + screenH) : '';
      document.getElementById('statsPill').textContent = fps + ' FPS | ' + rttStr + ' | ' + kbps + ' KB/s' + resStr;
      var modeTxt = touchMode === 'trackpad' ? '触控板' : '直触';
      document.getElementById('mobileHud').textContent = modeTxt + ' · ' + fps + ' FPS · ' + rttStr;
      frameCount = 0;
      bytesReceived = 0;
      lastStatsTime = now;
    }
  }, 1000);

  // Web Audio API PCM16 Player
  function initAudio() {
    if (!audioCtx) {
      var AC = window.AudioContext || window.webkitAudioContext;
      if (AC) audioCtx = new AC();
    }
    if (audioCtx && audioCtx.state === 'suspended') {
      audioCtx.resume().catch(function() {});
    }
  }

  function playPcm16(arrayBuf, offset, sampleRate, channels) {
    if (!audioCtx) initAudio();
    if (!audioCtx || audioCtx.state === 'suspended') return;
    var byteLen = arrayBuf.byteLength - offset;
    var samplesPerCh = Math.floor(byteLen / (2 * channels));
    if (samplesPerCh <= 0) return;
    var audioBuf = audioCtx.createBuffer(channels, samplesPerCh, sampleRate);
    var dv = new DataView(arrayBuf, offset, byteLen);
    var chData = [];
    for (var c = 0; c < channels; c++) chData.push(audioBuf.getChannelData(c));
    var idx = 0;
    for (var i = 0; i < samplesPerCh; i++) {
      for (var ch = 0; ch < channels; ch++) {
        chData[ch][i] = dv.getInt16(idx, true) / 32768.0;
        idx += 2;
      }
    }
    var src = audioCtx.createBufferSource();
    src.buffer = audioBuf;
    src.connect(audioCtx.destination);
    var now = audioCtx.currentTime;
    if (nextAudioTime < now || nextAudioTime > now + 0.35) nextAudioTime = now + 0.04;
    src.start(nextAudioTime);
    nextAudioTime += audioBuf.duration;
  }

  function updateAudioBtn() {
    var txt = audioOn ? '🔊 音频: 开' : '🔇 音频: 关';
    document.getElementById('audioBtn').textContent = txt;
    document.getElementById('msAudioBtn').textContent = txt;
  }

  function pushSettings() {
    sendJson({
      type: 'settings',
      monitorIndex: parseInt(document.getElementById('monitorSelect').value, 10) || 0,
      quality: parseInt(document.getElementById('qualitySlider').value, 10) || 72,
      fps: parseInt(document.getElementById('fpsSlider').value, 10) || 30,
      scale: parseInt(document.getElementById('scaleSelect').value, 10) || 100,
      audio: audioOn
    });
  }

  // Bind Desktop & Mobile synced controls
  document.getElementById('monitorSelect').onchange = function(e) {
    document.getElementById('mMonitorSelect').value = e.target.value; pushSettings();
  };
  document.getElementById('mMonitorSelect').onchange = function(e) {
    document.getElementById('monitorSelect').value = e.target.value; pushSettings();
  };
  document.getElementById('scaleSelect').onchange = function(e) {
    document.getElementById('mScaleSelect').value = e.target.value; pushSettings();
  };
  document.getElementById('mScaleSelect').onchange = function(e) {
    document.getElementById('scaleSelect').value = e.target.value; pushSettings();
  };
  function bindSlider(id1, id2, v1, v2) {
    function onIn(val) {
      document.getElementById(id1).value = val; document.getElementById(id2).value = val;
      document.getElementById(v1).textContent = val; document.getElementById(v2).textContent = val;
    }
    document.getElementById(id1).oninput = function(e) { onIn(e.target.value); };
    document.getElementById(id2).oninput = function(e) { onIn(e.target.value); };
    document.getElementById(id1).onchange = pushSettings;
    document.getElementById(id2).onchange = pushSettings;
  }
  bindSlider('qualitySlider', 'mQualitySlider', 'qualityVal', 'mQualityVal');
  bindSlider('fpsSlider', 'mFpsSlider', 'fpsVal', 'mFpsVal');

  document.getElementById('mSensSlider').oninput = function(e) {
    trackpadSens = parseInt(e.target.value, 10) / 10.0;
    document.getElementById('mSensVal').textContent = trackpadSens.toFixed(1);
  };

  function toggleAudio() {
    audioOn = !audioOn;
    if (audioOn) initAudio();
    updateAudioBtn();
    pushSettings();
  }
  document.getElementById('audioBtn').onclick = toggleAudio;
  document.getElementById('msAudioBtn').onclick = toggleAudio;

  function toggleFullscreen() {
    if (!document.fullscreenElement) {
      document.documentElement.requestFullscreen().then(function() {
        if (isMobileUi && screen.orientation && screen.orientation.lock) {
          screen.orientation.lock('landscape').catch(function(){});
        }
      }).catch(function(){ showToast('iOS 请添加到主屏幕体验全屏'); });
    } else {
      document.exitFullscreen().catch(function(){});
    }
  }
  document.getElementById('fsBtn').onclick = toggleFullscreen;
  document.getElementById('msFsBtn').onclick = function() { closeModals(); toggleFullscreen(); };

  document.getElementById('switchToMobileBtn').onclick = function() { applyUiMode(true); showToast('已切换手机触控界面'); };
  document.getElementById('msDesktopUiBtn').onclick = function() { closeModals(); applyUiMode(false); showToast('已切换桌面工具栏'); };

  document.getElementById('disconnectBtn').onclick = function() { if (ws) ws.close(); };
  document.getElementById('msDisconnectBtn').onclick = function() { closeModals(); if (ws) ws.close(); };

  document.getElementById('shortcutSelect').onchange = function(e) {
    if (e.target.value && canControl) { sendJson({ type: 'shortcut', name: e.target.value }); showToast('已发送快捷键'); }
    e.target.value = '';
    canvas.focus();
  };

  // Compact 5-byte binary mouse / 9-byte mouse event / 4-byte key event
  function sendBinaryMouseMove(nx, ny) {
    if (!ws || ws.readyState !== 1) return;
    curX = Math.max(0, Math.min(1, nx));
    curY = Math.max(0, Math.min(1, ny));
    var ux = Math.round(curX * 65535);
    var uy = Math.round(curY * 65535);
    binMoveBuf[0] = 3;
    binMoveBuf[1] = ux & 255; binMoveBuf[2] = (ux >> 8) & 255;
    binMoveBuf[3] = uy & 255; binMoveBuf[4] = (uy >> 8) & 255;
    ws.send(binMoveBuf);
  }

  function sendBinaryMouseEvent(actionCode, btnCode, nx, ny, delta) {
    if (!ws || ws.readyState !== 1) return;
    curX = Math.max(0, Math.min(1, nx));
    curY = Math.max(0, Math.min(1, ny));
    var ux = Math.round(curX * 65535);
    var uy = Math.round(curY * 65535);
    var sd = Math.max(-32768, Math.min(32767, delta | 0));
    binMouseEvtBuf[0] = 4;
    binMouseEvtBuf[1] = actionCode; binMouseEvtBuf[2] = btnCode;
    binMouseEvtBuf[3] = ux & 255; binMouseEvtBuf[4] = (ux >> 8) & 255;
    binMouseEvtBuf[5] = uy & 255; binMouseEvtBuf[6] = (uy >> 8) & 255;
    binMouseEvtBuf[7] = sd & 255; binMouseEvtBuf[8] = (sd >> 8) & 255;
    ws.send(binMouseEvtBuf);
  }

  function sendBinaryKey(vk, isDown) {
    if (!ws || ws.readyState !== 1) return;
    binKeyBuf[0] = 5;
    binKeyBuf[1] = isDown ? 1 : 0;
    binKeyBuf[2] = vk & 255; binKeyBuf[3] = (vk >> 8) & 255;
    ws.send(binKeyBuf);
  }

  function queueMouseMove(p) {
    var now = performance.now();
    if (now - lastMoveSent >= 4) {
      lastMoveSent = now;
      pendingMove = null;
      if (moveFlushTimer) { clearTimeout(moveFlushTimer); moveFlushTimer = null; }
      sendBinaryMouseMove(p.x, p.y);
    } else {
      pendingMove = p;
      if (!moveFlushTimer) {
        moveFlushTimer = setTimeout(function() {
          moveFlushTimer = null;
          if (pendingMove) {
            var pm = pendingMove; pendingMove = null;
            lastMoveSent = performance.now();
            sendBinaryMouseMove(pm.x, pm.y);
          }
        }, 4);
      }
    }
  }

  function clearPendingMove() {
    pendingMove = null;
    if (moveFlushTimer) { clearTimeout(moveFlushTimer); moveFlushTimer = null; }
  }

  // Zoom & Pan Transform
  function applyCanvasTransform() {
    if (zoom <= 1.01) {
      zoom = 1.0; panX = 0; panY = 0;
    } else {
      var maxPanX = (canvas.offsetWidth * (zoom - 1)) / 2 + 40;
      var maxPanY = (canvas.offsetHeight * (zoom - 1)) / 2 + 40;
      panX = Math.max(-maxPanX, Math.min(maxPanX, panX));
      panY = Math.max(-maxPanY, Math.min(maxPanY, panY));
    }
    canvas.style.transform = 'translate(' + panX.toFixed(1) + 'px,' + panY.toFixed(1) + 'px) scale(' + zoom.toFixed(3) + ')';
    document.getElementById('mZoomBtn').textContent = '🔍 ' + zoom.toFixed(1) + 'x';
  }

  function resetZoom() { zoom = 1.0; panX = 0; panY = 0; applyCanvasTransform(); }
  document.getElementById('mZoomBtn').onclick = function() {
    if (zoom > 1.05) { resetZoom(); }
    else { zoom = 2.0; applyCanvasTransform(); showToast('已放大 2.0x（双指可自由缩放平移）'); }
  };
  document.getElementById('msResetZoomBtn').onclick = function() { resetZoom(); closeModals(); };

  function updateTouchModeUi() {
    var isTp = touchMode === 'trackpad';
    document.getElementById('mModeBtn').textContent = isTp ? '🖱️ 触控板' : '👆 直触';
    document.getElementById('mModeBtn').classList.toggle('active', isTp);
    document.getElementById('msModeBtn').textContent = isTp ? '🖱️ 触控板模式' : '👆 直触模式';
  }
  function toggleTouchMode() {
    touchMode = (touchMode === 'trackpad') ? 'direct' : 'trackpad';
    updateTouchModeUi();
    showToast(touchMode === 'trackpad' ? '触控板模式：单指移光标，双击按住可拖拽' : '直触模式：点哪控哪，长按右键');
  }
  document.getElementById('mModeBtn').onclick = toggleTouchMode;
  document.getElementById('msModeBtn').onclick = toggleTouchMode;

  function getNormPos(clientX, clientY) {
    var rect = canvas.getBoundingClientRect();
    var nx = (clientX - rect.left) / Math.max(1, rect.width);
    var ny = (clientY - rect.top) / Math.max(1, rect.height);
    if (nx < 0) nx = 0; if (nx > 1) nx = 1;
    if (ny < 0) ny = 0; if (ny > 1) ny = 1;
    return { x: nx, y: ny };
  }
  function mapBtnCode(b) { return b === 2 ? 1 : (b === 1 ? 2 : 0); }

  // Desktop Mouse Events (non-touch pointerType)
  canvas.addEventListener('contextmenu', function(e) { e.preventDefault(); });
  canvas.addEventListener('pointerdown', function(e) {
    if (e.pointerType === 'touch') return;
    initAudio();
    canvas.focus();
    if (!canControl) return;
    e.preventDefault();
    clearPendingMove();
    var p = getNormPos(e.clientX, e.clientY);
    sendBinaryMouseEvent(1, mapBtnCode(e.button), p.x, p.y, 0);
  });
  canvas.addEventListener('pointerup', function(e) {
    if (e.pointerType === 'touch') return;
    if (!canControl) return;
    e.preventDefault();
    clearPendingMove();
    var p = getNormPos(e.clientX, e.clientY);
    sendBinaryMouseEvent(2, mapBtnCode(e.button), p.x, p.y, 0);
  });
  canvas.addEventListener('pointermove', function(e) {
    if (e.pointerType === 'touch') return;
    if (!canControl) return;
    queueMouseMove(getNormPos(e.clientX, e.clientY));
  });
  canvas.addEventListener('wheel', function(e) {
    if (!canControl) return;
    e.preventDefault();
    clearPendingMove();
    var p = getNormPos(e.clientX, e.clientY);
    sendBinaryMouseEvent(3, 0, p.x, p.y, e.deltaY < 0 ? 120 : -120);
  }, { passive: false });

  // Mobile Multi-Touch Engine (Trackpad + Direct Touch + Pinch Zoom/Pan + 2-Finger Scroll & Right Click)
  var tState = {
    count: 0, startTime: 0, startX: 0, startY: 0, lastX: 0, lastY: 0, moved: 0,
    lastTapTime: 0, isDraggingLeft: false, longPressTimer: null, longPressFired: false,
    pinchStartDist: 0, pinchStartZoom: 1, twoStartMidX: 0, twoStartMidY: 0,
    twoLastMidX: 0, twoLastMidY: 0, twoStartPanX: 0, twoStartPanY: 0,
    twoMoved: 0, twoScrollAccum: 0, twoIsPinch: false
  };

  function dist2(t1, t2) {
    var dx = t1.clientX - t2.clientX, dy = t1.clientY - t2.clientY;
    return Math.sqrt(dx * dx + dy * dy);
  }

  stage.addEventListener('touchstart', function(e) {
    initAudio();
    if (e.target !== canvas && e.target !== stage) return;
    e.preventDefault();
    clearTimeout(tState.longPressTimer);
    tState.longPressFired = false;

    if (e.touches.length === 1) {
      var t = e.touches[0];
      var now = performance.now();
      tState.count = 1;
      tState.startTime = now;
      tState.startX = tState.lastX = t.clientX;
      tState.startY = tState.lastY = t.clientY;
      tState.moved = 0;

      if (touchMode === 'trackpad') {
        // Double-tap-and-hold enters Left-Button Drag Mode
        if (now - tState.lastTapTime < 280 && canControl) {
          tState.isDraggingLeft = true;
          clearPendingMove();
          sendBinaryMouseEvent(1, 0, curX, curY, 0);
          if (navigator.vibrate) navigator.vibrate(15);
        }
      } else if (canControl) {
        // Direct touch: move immediately & arm long-press right-click
        var p = getNormPos(t.clientX, t.clientY);
        sendBinaryMouseMove(p.x, p.y);
        tState.longPressTimer = setTimeout(function() {
          if (tState.count === 1 && tState.moved < 12) {
            tState.longPressFired = true;
            sendBinaryMouseEvent(1, 1, curX, curY, 0);
            sendBinaryMouseEvent(2, 1, curX, curY, 0);
            if (navigator.vibrate) navigator.vibrate(25);
            showToast('右键点击');
          }
        }, 460);
      }
    } else if (e.touches.length === 2) {
      if (tState.isDraggingLeft) {
        sendBinaryMouseEvent(2, 0, curX, curY, 0);
        tState.isDraggingLeft = false;
      }
      var a = e.touches[0], b = e.touches[1];
      tState.count = 2;
      tState.startTime = performance.now();
      tState.pinchStartDist = Math.max(10, dist2(a, b));
      tState.pinchStartZoom = zoom;
      tState.twoStartMidX = tState.twoLastMidX = (a.clientX + b.clientX) / 2;
      tState.twoStartMidY = tState.twoLastMidY = (a.clientY + b.clientY) / 2;
      tState.twoStartPanX = panX;
      tState.twoStartPanY = panY;
      tState.twoMoved = 0;
      tState.twoScrollAccum = 0;
      tState.twoIsPinch = false;
    }
  }, { passive: false });

  stage.addEventListener('touchmove', function(e) {
    if (e.target !== canvas && e.target !== stage) return;
    e.preventDefault();

    if (e.touches.length === 1 && tState.count === 1) {
      var t = e.touches[0];
      var dx = t.clientX - tState.lastX;
      var dy = t.clientY - tState.lastY;
      tState.lastX = t.clientX;
      tState.lastY = t.clientY;
      tState.moved += Math.abs(dx) + Math.abs(dy);
      if (tState.moved > 12) clearTimeout(tState.longPressTimer);

      if (!canControl) return;
      if (touchMode === 'trackpad') {
        var rect = canvas.getBoundingClientRect();
        var scaleW = Math.max(240, rect.width / zoom);
        var scaleH = Math.max(160, rect.height / zoom);
        var nx = curX + (dx * trackpadSens) / scaleW;
        var ny = curY + (dy * trackpadSens) / scaleH;
        queueMouseMove({ x: Math.max(0, Math.min(1, nx)), y: Math.max(0, Math.min(1, ny)) });
      } else if (!tState.longPressFired) {
        if (!tState.isDraggingLeft && tState.moved > 10) {
          tState.isDraggingLeft = true;
          var p0 = getNormPos(tState.startX, tState.startY);
          sendBinaryMouseEvent(1, 0, p0.x, p0.y, 0);
        }
        queueMouseMove(getNormPos(t.clientX, t.clientY));
      }
    } else if (e.touches.length === 2 && tState.count === 2) {
      var a = e.touches[0], b = e.touches[1];
      var curDist = dist2(a, b);
      var midX = (a.clientX + b.clientX) / 2;
      var midY = (a.clientY + b.clientY) / 2;
      var dMidX = midX - tState.twoLastMidX;
      var dMidY = midY - tState.twoLastMidY;
      tState.twoLastMidX = midX;
      tState.twoLastMidY = midY;
      tState.twoMoved += Math.abs(dMidX) + Math.abs(dMidY) + Math.abs(curDist - tState.pinchStartDist) * 0.2;

      var distRatio = curDist / tState.pinchStartDist;
      if (Math.abs(distRatio - 1) > 0.14 || zoom > 1.05) {
        tState.twoIsPinch = true;
      }

      if (tState.twoIsPinch) {
        zoom = Math.max(1.0, Math.min(4.0, tState.pinchStartZoom * distRatio));
        panX = tState.twoStartPanX + (midX - tState.twoStartMidX);
        panY = tState.twoStartPanY + (midY - tState.twoStartMidY);
        applyCanvasTransform();
      } else if (canControl) {
        // Two-finger vertical scroll wheel
        tState.twoScrollAccum += dMidY;
        if (Math.abs(tState.twoScrollAccum) >= 18) {
          var steps = Math.trunc(tState.twoScrollAccum / 18);
          tState.twoScrollAccum -= steps * 18;
          sendBinaryMouseEvent(3, 0, curX, curY, steps * 120);
        }
      }
    }
  }, { passive: false });

  stage.addEventListener('touchend', function(e) {
    if (e.target !== canvas && e.target !== stage) return;
    e.preventDefault();
    clearTimeout(tState.longPressTimer);
    var elapsed = performance.now() - tState.startTime;

    if (tState.count === 1 && e.touches.length === 0) {
      if (tState.isDraggingLeft) {
        clearPendingMove();
        sendBinaryMouseEvent(2, 0, curX, curY, 0);
        tState.isDraggingLeft = false;
      } else if (!tState.longPressFired && elapsed < 260 && tState.moved < 14 && canControl) {
        clearPendingMove();
        var pos = (touchMode === 'direct') ? getNormPos(tState.lastX, tState.lastY) : { x: curX, y: curY };
        sendBinaryMouseEvent(1, 0, pos.x, pos.y, 0);
        sendBinaryMouseEvent(2, 0, pos.x, pos.y, 0);
        tState.lastTapTime = performance.now();
      }
      tState.count = 0;
    } else if (tState.count === 2 && e.touches.length === 0) {
      // Two-finger quick tap -> Right Click!
      if (!tState.twoIsPinch && elapsed < 260 && tState.twoMoved < 24 && canControl) {
        clearPendingMove();
        sendBinaryMouseEvent(1, 1, curX, curY, 0);
        sendBinaryMouseEvent(2, 1, curX, curY, 0);
        if (navigator.vibrate) navigator.vibrate(20);
      }
      tState.count = 0;
    }
  }, { passive: false });

  // Mobile Draggable FAB
  var fab = document.getElementById('mobileFab');
  var fabDrag = { active: false, sx: 0, sy: 0, ox: 0, oy: 0, moved: 0 };
  fab.addEventListener('touchstart', function(e) {
    var t = e.touches[0];
    var r = fab.getBoundingClientRect();
    fabDrag = { active: true, sx: t.clientX, sy: t.clientY, ox: r.left, oy: r.top, moved: 0 };
  }, { passive: true });
  fab.addEventListener('touchmove', function(e) {
    if (!fabDrag.active) return;
    e.preventDefault();
    var t = e.touches[0];
    var dx = t.clientX - fabDrag.sx, dy = t.clientY - fabDrag.sy;
    fabDrag.moved += Math.abs(dx) + Math.abs(dy);
    var nx = Math.max(6, Math.min(window.innerWidth - 52, fabDrag.ox + dx));
    var ny = Math.max(6, Math.min(window.innerHeight - 52, fabDrag.oy + dy));
    fab.style.left = nx + 'px'; fab.style.top = ny + 'px'; fab.style.right = 'auto';
  }, { passive: false });
  fab.addEventListener('touchend', function() {
    fabDrag.active = false;
    if (fabDrag.moved < 15) {
      document.getElementById('mobileSheet').classList.remove('hidden');
    }
  });
  fab.onclick = function() {
    if (fabDrag.moved < 15) document.getElementById('mobileSheet').classList.remove('hidden');
  };

  // Mobile Quick Dock Buttons
  var dragHoldLock = false;
  var leftBtn = document.getElementById('mLeftBtn');
  var leftHoldTimer = null;
  leftBtn.addEventListener('touchstart', function(e) {
    e.preventDefault();
    initAudio();
    if (!canControl) return;
    leftHoldTimer = setTimeout(function() {
      dragHoldLock = !dragHoldLock;
      leftBtn.classList.toggle('drag-on', dragHoldLock);
      leftBtn.textContent = dragHoldLock ? '拖拽中' : '左键';
      sendBinaryMouseEvent(dragHoldLock ? 1 : 2, 0, curX, curY, 0);
      showToast(dragHoldLock ? '已按住左键（滑动触控板拖拽）' : '已松开左键');
      leftHoldTimer = null;
    }, 350);
  }, { passive: false });
  leftBtn.addEventListener('touchend', function(e) {
    e.preventDefault();
    if (leftHoldTimer) {
      clearTimeout(leftHoldTimer); leftHoldTimer = null;
      if (dragHoldLock) {
        dragHoldLock = false;
        leftBtn.classList.remove('drag-on'); leftBtn.textContent = '左键';
        sendBinaryMouseEvent(2, 0, curX, curY, 0);
      } else if (canControl) {
        sendBinaryMouseEvent(1, 0, curX, curY, 0);
        sendBinaryMouseEvent(2, 0, curX, curY, 0);
      }
    }
  }, { passive: false });
  leftBtn.onclick = function() {
    if (!isTouchDevice && canControl) {
      sendBinaryMouseEvent(1, 0, curX, curY, 0); sendBinaryMouseEvent(2, 0, curX, curY, 0);
    }
  };

  document.getElementById('mRightBtn').onclick = function() {
    initAudio();
    if (!canControl) return;
    sendBinaryMouseEvent(1, 1, curX, curY, 0);
    sendBinaryMouseEvent(2, 1, curX, curY, 0);
  };
  document.getElementById('mMenuBtn').onclick = function() {
    document.getElementById('mobileSheet').classList.remove('hidden');
  };
  document.getElementById('msDockBtn').onclick = function() {
    dockVisible = !dockVisible;
    document.getElementById('mobileDock').classList.toggle('visible', dockVisible);
    document.getElementById('msDockBtn').textContent = dockVisible ? '底栏: 显示' : '底栏: 隐藏';
  };

  // Mobile IME & Virtual Function Keys
  var keyBar = document.getElementById('mobileKeyBar');
  var imeInput = document.getElementById('mImeInput');
  document.getElementById('mKeyBtn').onclick = function() {
    keyBar.classList.toggle('visible');
    if (keyBar.classList.contains('visible')) {
      setTimeout(function() { imeInput.focus(); }, 60);
    }
  };
  document.getElementById('mImeCloseBtn').onclick = function() {
    keyBar.classList.remove('visible');
    imeInput.blur();
  };
  function sendImeText() {
    var t = imeInput.value;
    if (!canControl) { showToast('当前仅观看模式'); return; }
    if (t) {
      sendJson({ type: 'text', text: t });
      imeInput.value = '';
    } else {
      sendBinaryKey(13, true); sendBinaryKey(13, false);
    }
  }
  document.getElementById('mImeSendBtn').onclick = sendImeText;
  imeInput.onkeydown = function(e) {
    if (e.key === 'Enter') { e.preventDefault(); sendImeText(); }
    else if (e.key === 'Backspace' && imeInput.value === '' && canControl) {
      e.preventDefault(); sendBinaryKey(8, true); sendBinaryKey(8, false);
    }
  };

  function releaseLatchedMods() {
    Object.keys(latchedMods).forEach(function(vkStr) {
      if (latchedMods[vkStr]) {
        sendBinaryKey(parseInt(vkStr, 10), false);
        latchedMods[vkStr] = false;
      }
    });
    document.querySelectorAll('#mVkeyRow .vkey[data-mod]').forEach(function(b) { b.classList.remove('latched'); });
  }

  document.getElementById('mVkeyRow').addEventListener('click', function(e) {
    var btn = e.target.closest('button');
    if (!btn || !canControl) return;
    if (btn.dataset.mod) {
      var mvk = parseInt(btn.dataset.mod, 10);
      var on = !latchedMods[mvk];
      latchedMods[mvk] = on;
      btn.classList.toggle('latched', on);
      sendBinaryKey(mvk, on);
    } else if (btn.dataset.vk) {
      var vk = parseInt(btn.dataset.vk, 10);
      sendBinaryKey(vk, true);
      sendBinaryKey(vk, false);
      releaseLatchedMods();
    } else if (btn.dataset.sc) {
      sendJson({ type: 'shortcut', name: btn.dataset.sc });
    }
  });

  document.querySelectorAll('#mobileSheet [data-sc]').forEach(function(btn) {
    btn.onclick = function() {
      if (canControl) { sendJson({ type: 'shortcut', name: btn.dataset.sc }); closeModals(); }
    };
  });

  // Desktop Keyboard VK Mapping
  var CODE_TO_VK = {
    Backspace:0x08, Tab:0x09, Enter:0x0D, ShiftLeft:0xA0, ShiftRight:0xA1,
    ControlLeft:0xA2, ControlRight:0xA3, AltLeft:0xA4, AltRight:0xA5,
    Pause:0x13, CapsLock:0x14, Escape:0x1B, Space:0x20, PageUp:0x21, PageDown:0x22,
    End:0x23, Home:0x24, ArrowLeft:0x25, ArrowUp:0x26, ArrowRight:0x27, ArrowDown:0x28,
    PrintScreen:0x2C, Insert:0x2D, Delete:0x2E, MetaLeft:0x5B, MetaRight:0x5C, ContextMenu:0x5D,
    Semicolon:0xBA, Equal:0xBB, Comma:0xBC, Minus:0xBD, Period:0xBE, Slash:0xBF,
    Backquote:0xC0, BracketLeft:0xDB, Backslash:0xDC, BracketRight:0xDD, Quote:0xDE,
    NumLock:0x90, ScrollLock:0x91, NumpadMultiply:0x6A, NumpadAdd:0x6B,
    NumpadSubtract:0x6D, NumpadDecimal:0x6E, NumpadDivide:0x6F, NumpadEnter:0x0D
  };
  for (var i = 0; i <= 9; i++) { CODE_TO_VK['Digit' + i] = 0x30 + i; CODE_TO_VK['Numpad' + i] = 0x60 + i; }
  for (var c = 65; c <= 90; c++) { CODE_TO_VK['Key' + String.fromCharCode(c)] = c; }
  for (var f = 1; f <= 12; f++) { CODE_TO_VK['F' + f] = 0x6F + f; }

  function isModalOrInputActive() {
    var ae = document.activeElement;
    if (ae && (ae.tagName === 'INPUT' || ae.tagName === 'TEXTAREA')) return true;
    return !document.getElementById('clipModal').classList.contains('hidden') ||
           !document.getElementById('fileModal').classList.contains('hidden') ||
           !document.getElementById('mobileSheet').classList.contains('hidden') ||
           !document.getElementById('loginView').classList.contains('hidden');
  }

  window.addEventListener('keydown', function(e) {
    if (!canControl || isModalOrInputActive()) return;
    var vk = CODE_TO_VK[e.code] || e.keyCode;
    if (vk > 0) { e.preventDefault(); sendBinaryKey(vk, true); }
  });
  window.addEventListener('keyup', function(e) {
    if (!canControl || isModalOrInputActive()) return;
    var vk = CODE_TO_VK[e.code] || e.keyCode;
    if (vk > 0) { e.preventDefault(); sendBinaryKey(vk, false); }
  });

  // Clipboard & File Modals
  function openClipModal() {
    closeModals();
    document.getElementById('clipModal').classList.remove('hidden');
    sendJson({ type: 'clipboard_get' });
  }
  document.getElementById('clipBtn').onclick = openClipModal;
  document.getElementById('msClipBtn').onclick = openClipModal;
  document.getElementById('getClipBtn').onclick = function() { sendJson({ type: 'clipboard_get' }); };
  document.getElementById('sendClipBtn').onclick = function() {
    sendJson({ type: 'clipboard_set', text: document.getElementById('clipTextarea').value });
    showToast('已发送到主机剪贴板');
  };
  document.getElementById('typeTextBtn').onclick = function() {
    if (!canControl) { showToast('当前仅观看模式'); return; }
    sendJson({ type: 'text', text: document.getElementById('clipTextarea').value });
    showToast('已键入到主机光标处');
    closeModals();
  };
  document.getElementById('copyLocalBtn').onclick = function() {
    var t = document.getElementById('clipTextarea').value;
    if (navigator.clipboard && navigator.clipboard.writeText) {
      navigator.clipboard.writeText(t).then(function() { showToast('已复制到本机剪贴板'); });
    } else {
      document.getElementById('clipTextarea').select();
      document.execCommand('copy');
      showToast('已复制到本机剪贴板');
    }
  };

  function openFileModal() {
    closeModals();
    document.getElementById('fileModal').classList.remove('hidden');
    loadFileList();
  }
  document.getElementById('fileBtn').onclick = openFileModal;
  document.getElementById('msFileBtn').onclick = openFileModal;
  document.getElementById('refreshFilesBtn').onclick = loadFileList;

  var dropZone = document.getElementById('dropZone');
  var fileInput = document.getElementById('fileInput');
  dropZone.onclick = function() { fileInput.click(); };
  dropZone.ondragover = function(e) { e.preventDefault(); dropZone.classList.add('drag'); };
  dropZone.ondragleave = function() { dropZone.classList.remove('drag'); };
  dropZone.ondrop = function(e) {
    e.preventDefault(); dropZone.classList.remove('drag');
    if (e.dataTransfer.files && e.dataTransfer.files.length > 0) uploadFilesSequentially(Array.from(e.dataTransfer.files));
  };
  fileInput.onchange = function() {
    if (fileInput.files && fileInput.files.length > 0) {
      uploadFilesSequentially(Array.from(fileInput.files));
      fileInput.value = '';
    }
  };

  function uploadFilesSequentially(files) {
    var idx = 0;
    function next() {
      if (idx >= files.length) {
        document.getElementById('uploadStatus').classList.add('hidden');
        document.getElementById('uploadProgressWrap').classList.add('hidden');
        loadFileList();
        return;
      }
      var f = files[idx++];
      var st = document.getElementById('uploadStatus');
      var pw = document.getElementById('uploadProgressWrap');
      var pf = document.getElementById('uploadProgressFill');
      st.textContent = '正在上传: ' + f.name + ' (' + formatSize(f.size) + ')';
      st.classList.remove('hidden'); pw.classList.remove('hidden'); pf.style.width = '0%';
      var xhr = new XMLHttpRequest();
      xhr.open('POST', '/api/files/upload?name=' + encodeURIComponent(f.name) + '&token=' + encodeURIComponent(token));
      xhr.upload.onprogress = function(ev) {
        if (ev.lengthComputable) pf.style.width = Math.round((ev.loaded / ev.total) * 100) + '%';
      };
      xhr.onload = function() { showToast(xhr.status === 200 ? ('上传成功: ' + f.name) : ('上传失败: ' + f.name)); next(); };
      xhr.onerror = function() { showToast('上传失败: ' + f.name); next(); };
      xhr.send(f);
    }
    next();
  }

  function loadFileList() {
    var listEl = document.getElementById('fileList');
    listEl.innerHTML = '<div style=""color:var(--muted);font-size:13px;padding:12px;"">加载中...</div>';
    fetch('/api/files?token=' + encodeURIComponent(token)).then(function(r) {
      if (!r.ok) throw new Error('HTTP ' + r.status);
      return r.json();
    }).then(function(data) {
      var files = data.files || [];
      if (files.length === 0) {
        listEl.innerHTML = '<div style=""color:var(--muted);font-size:13px;padding:18px;text-align:center;"">共享目录暂无文件</div>';
        return;
      }
      listEl.innerHTML = '';
      files.forEach(function(f) {
        var row = document.createElement('div');
        row.className = 'file-row';
        row.innerHTML =
          '<div class=""file-name"" title=""' + esc(f.name) + '"">📄 ' + esc(f.name) + '</div>' +
          '<div class=""file-meta"">' + formatSize(f.size) + '</div>' +
          '<a class=""btn btn-sm"" href=""/api/files/download?name=' + encodeURIComponent(f.name) + '&token=' + encodeURIComponent(token) + '"">下载</a>' +
          '<button class=""btn btn-danger btn-sm"">删</button>';
        row.querySelector('button').onclick = function() {
          fetch('/api/files?name=' + encodeURIComponent(f.name) + '&token=' + encodeURIComponent(token), { method: 'DELETE' })
            .then(function() { showToast('已删除: ' + f.name); loadFileList(); });
        };
        listEl.appendChild(row);
      });
    }).catch(function(e) {
      listEl.innerHTML = '<div style=""color:#fca5a5;font-size:13px;padding:12px;"">获取列表失败: ' + esc(e.message) + '</div>';
    });
  }

  function formatSize(bytes) {
    if (bytes < 1024) return bytes + ' B';
    if (bytes < 1048576) return (bytes / 1024).toFixed(1) + ' KB';
    if (bytes < 1073741824) return (bytes / 1048576).toFixed(2) + ' MB';
    return (bytes / 1073741824).toFixed(2) + ' GB';
  }
})();
</script>
</body>
</html>";
        }
    }
}
