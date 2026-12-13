using System;

namespace LanCast.Web
{
    public static class WebClientAssets
    {
        public static string GetIndexHtml()
        {
            return @"<!DOCTYPE html>
<html lang=""zh-CN"">
<head>
<meta charset=""utf-8"">
<meta name=""viewport"" content=""width=device-width, initial-scale=1.0, maximum-scale=1.0, user-scalable=no"">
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
  * { box-sizing: border-box; margin: 0; padding: 0; }
  html, body {
    width: 100%; height: 100%; overflow: hidden;
    background: var(--bg); color: var(--text);
    font-family: 'Segoe UI', 'Microsoft YaHei', system-ui, sans-serif;
    user-select: none;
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
    border: 1px solid var(--border); border-radius: 16px; padding: 28px;
    box-shadow: 0 24px 60px rgba(0,0,0,.55);
  }
  .logo {
    display: flex; align-items: center; gap: 12px; margin-bottom: 18px;
  }
  .logo-badge {
    width: 44px; height: 44px; border-radius: 12px;
    background: linear-gradient(135deg, #3b82f6, #06b6d4);
    display: flex; align-items: center; justify-content: center;
    font-weight: 800; font-size: 18px; color: #fff;
  }
  .logo h1 { font-size: 20px; font-weight: 700; }
  .logo p { font-size: 12px; color: var(--muted); margin-top: 2px; }
  .host-meta {
    background: var(--panel2); border: 1px solid var(--border); border-radius: 10px;
    padding: 12px 14px; margin-bottom: 18px; font-size: 13px; line-height: 1.7;
  }
  .host-meta b { color: #93c5fd; }
  .field { margin-bottom: 14px; }
  .field label { display: block; font-size: 12px; color: var(--muted); margin-bottom: 6px; }
  .field input {
    width: 100%; padding: 10px 12px; border-radius: 8px;
    border: 1px solid var(--border); background: #0f172a; color: var(--text);
    font-size: 14px; outline: none;
  }
  .field input:focus { border-color: var(--accent); }
  .btn {
    display: inline-flex; align-items: center; justify-content: center; gap: 6px;
    padding: 9px 14px; border-radius: 8px; border: 1px solid transparent;
    background: var(--accent); color: #fff; font-size: 13px; font-weight: 600;
    cursor: pointer; transition: .15s; white-space: nowrap;
  }
  .btn:hover { background: var(--accent-hover); }
  .btn-secondary { background: var(--panel2); border-color: var(--border); color: var(--text); }
  .btn-secondary:hover { background: #263659; }
  .btn-danger { background: #dc2626; }
  .btn-danger:hover { background: #b91c1c; }
  .btn-success { background: #059669; }
  .btn-sm { padding: 5px 10px; font-size: 12px; border-radius: 6px; }
  .btn-full { width: 100%; padding: 11px; font-size: 15px; }
  .error-msg {
    margin-top: 12px; padding: 9px 12px; border-radius: 8px;
    background: #7f1d1d55; border: 1px solid #ef444488; color: #fecaca;
    font-size: 13px;
  }
  .spinner {
    width: 28px; height: 28px; border: 3px solid #334155; border-top-color: var(--accent);
    border-radius: 50%; animation: spin .8s linear infinite; margin: 0 auto 12px;
  }
  @keyframes spin { to { transform: rotate(360deg); } }

  /* Workspace */
  #viewerView { display: flex; flex-direction: column; width: 100%; height: 100%; }
  #toolbar {
    display: flex; align-items: center; gap: 8px; flex-wrap: wrap;
    padding: 8px 12px; background: var(--panel); border-bottom: 1px solid var(--border);
    z-index: 20; font-size: 12px;
  }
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
  select, .tb-input {
    background: #0f172a; color: var(--text); border: 1px solid var(--border);
    border-radius: 6px; padding: 4px 8px; font-size: 12px; outline: none;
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
    display: flex; align-items: center; justify-content: center;
  }
  #screenCanvas {
    max-width: 100%; max-height: 100%; display: block;
    cursor: default; outline: none; touch-action: none;
  }

  /* Drawers / Modals */
  .modal-backdrop {
    position: fixed; inset: 0; background: rgba(2,6,23,.72);
    display: flex; align-items: center; justify-content: center; z-index: 60; padding: 16px;
  }
  .modal {
    width: 100%; max-width: 560px; max-height: 85vh; display: flex; flex-direction: column;
    background: var(--panel); border: 1px solid var(--border); border-radius: 14px;
    overflow: hidden; box-shadow: 0 24px 60px rgba(0,0,0,.6);
  }
  .modal-head {
    display: flex; align-items: center; justify-content: space-between;
    padding: 14px 18px; border-bottom: 1px solid var(--border); font-weight: 700;
  }
  .modal-body { padding: 16px 18px; overflow-y: auto; flex: 1; }
  textarea {
    width: 100%; min-height: 110px; background: #0f172a; color: var(--text);
    border: 1px solid var(--border); border-radius: 8px; padding: 10px;
    font-family: inherit; font-size: 13px; resize: vertical; user-select: text;
  }
  .drop-zone {
    border: 2px dashed #3b82f688; border-radius: 10px; padding: 20px; text-align: center;
    background: #0f172a88; color: var(--muted); cursor: pointer; margin-bottom: 14px;
    transition: .15s;
  }
  .drop-zone.drag { background: #1d4ed833; border-color: #60a5fa; color: #fff; }
  .file-row {
    display: flex; align-items: center; justify-content: space-between; gap: 10px;
    padding: 9px 10px; border-bottom: 1px solid #1e293b; font-size: 13px;
  }
  .file-name { flex: 1; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
  .file-meta { font-size: 11px; color: var(--muted); white-space: nowrap; }
  .progress-bar {
    height: 6px; border-radius: 4px; background: #1e293b; overflow: hidden; margin: 8px 0 12px;
  }
  .progress-fill { height: 100%; width: 0%; background: var(--accent); transition: width .1s; }
  .toast {
    position: fixed; bottom: 18px; right: 18px; z-index: 80;
    background: #1e293b; border: 1px solid var(--accent); color: #fff;
    padding: 10px 16px; border-radius: 10px; font-size: 13px;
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
        <p>高清低延迟投屏 · 远程键鼠 · 音频 · 文件与剪贴板</p>
      </div>
    </div>
    <div class=""host-meta"" id=""hostMeta"">正在获取主机信息...</div>
    <div id=""loginForm"">
      <div class=""field"">
        <label>我的设备名称</label>
        <input id=""clientNameInput"" type=""text"" placeholder=""例如: 手机浏览器 / 笔记本"" value=""浏览器客户端"">
      </div>
      <div class=""field"" id=""passwordField"">
        <label>连接访问密码</label>
        <input id=""passwordInput"" type=""password"" placeholder=""请输入主机显示的访问密码"" autocomplete=""off"">
      </div>
      <button class=""btn btn-full"" id=""connectBtn"">连接并开始投屏</button>
      <div id=""loginError"" class=""error-msg hidden""></div>
    </div>
  </div>
</div>

<div id=""viewerView"" class=""hidden"">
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
        <input id=""qualitySlider"" type=""range"" min=""20"" max=""92"" value=""72"">
        <span id=""qualityVal"">72</span>
      </div>
      <div class=""slider-wrap"">
        <span>帧率</span>
        <input id=""fpsSlider"" type=""range"" min=""5"" max=""60"" value=""30"">
        <span id=""fpsVal"">30</span>
      </div>
    </div>

    <div class=""tb-group"">
      <button class=""btn btn-secondary btn-sm"" id=""audioBtn"" title=""系统声音开关"">🔊 音频: 开</button>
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
      <button class=""btn btn-secondary btn-sm"" id=""clipBtn"">📋 剪贴板/文本</button>
      <button class=""btn btn-secondary btn-sm"" id=""fileBtn"">📁 文件传输</button>
    </div>

    <div class=""tb-group"">
      <span class=""stats-pill"" id=""statsPill"">0 FPS | -- ms | 0 KB/s</span>
      <button class=""btn btn-secondary btn-sm"" id=""fsBtn"">⛶ 全屏</button>
      <button class=""btn btn-danger btn-sm"" id=""disconnectBtn"">断开</button>
    </div>
  </div>

  <div id=""stage"">
    <canvas id=""screenCanvas"" tabindex=""0""></canvas>
  </div>
</div>

<!-- Clipboard & Unicode Input Modal -->
<div id=""clipModal"" class=""modal-backdrop hidden"">
  <div class=""modal"">
    <div class=""modal-head"">
      <span>📋 剪贴板双向同步 &amp; 中文文本直输</span>
      <button class=""btn btn-secondary btn-sm"" onclick=""closeModals()"">关闭</button>
    </div>
    <div class=""modal-body"">
      <div style=""margin-bottom:10px; font-size:12px; color:var(--muted);"">
        可在此同步主机剪贴板内容，或直接将中文/长文本注入到主机当前光标位置：
      </div>
      <textarea id=""clipTextarea"" placeholder=""在此输入或粘贴文本...""></textarea>
      <div style=""display:flex; gap:8px; flex-wrap:wrap; margin-top:12px;"">
        <button class=""btn btn-sm"" id=""sendClipBtn"">发送到主机剪贴板</button>
        <button class=""btn btn-success btn-sm"" id=""typeTextBtn"">直接键入到主机光标处</button>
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
      <span>📁 局域网文件传输</span>
      <div style=""display:flex; gap:6px;"">
        <button class=""btn btn-secondary btn-sm"" id=""refreshFilesBtn"">刷新</button>
        <button class=""btn btn-secondary btn-sm"" onclick=""closeModals()"">关闭</button>
      </div>
    </div>
    <div class=""modal-body"">
      <div id=""dropZone"" class=""drop-zone"">
        拖拽文件到此处，或 <b>点击选择文件</b> 上传至主机共享目录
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

  // Reusable zero-GC binary buffers for ultra-low-latency mouse & key input
  var binMoveBuf = new Uint8Array(5);
  var binMouseEvtBuf = new Uint8Array(9);
  var binKeyBuf = new Uint8Array(4);

  var canvas = document.getElementById('screenCanvas');
  var ctx = canvas.getContext('2d', { alpha: false, desynchronized: true }) || canvas.getContext('2d');
  if (ctx) ctx.imageSmoothingQuality = 'low';

  // Toast helper
  var toastTimer = null;
  function showToast(msg) {
    var el = document.getElementById('toast');
    el.textContent = msg;
    el.classList.remove('hidden');
    clearTimeout(toastTimer);
    toastTimer = setTimeout(function() { el.classList.add('hidden'); }, 2600);
  }

  window.closeModals = function() {
    document.getElementById('clipModal').classList.add('hidden');
    document.getElementById('fileModal').classList.add('hidden');
    canvas.focus();
  };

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
  }).catch(function() {
    document.getElementById('hostMeta').textContent = '无法读取主机状态，请刷新重试。';
  });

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

  // Connect button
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
        clientName: document.getElementById('clientNameInput').value || '浏览器客户端',
        clientType: 'web'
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
    if (ws && ws.readyState === 1) {
      ws.send(JSON.stringify(obj));
    }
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
      updatePermBadge();
      populateMonitors(msg.monitors || [], msg.settings ? msg.settings.monitorIndex : 0);
      if (msg.settings) {
        document.getElementById('qualitySlider').value = msg.settings.quality || 72;
        document.getElementById('qualityVal').textContent = msg.settings.quality || 72;
        document.getElementById('fpsSlider').value = msg.settings.fps || 25;
        document.getElementById('fpsVal').textContent = msg.settings.fps || 25;
        document.getElementById('scaleSelect').value = String(msg.settings.scale || 100);
        audioOn = !!msg.audioEnabled && !!msg.settings.audio;
        updateAudioBtn();
      }
      document.getElementById('loginView').classList.add('hidden');
      document.getElementById('viewerView').classList.remove('hidden');
      canvas.focus();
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
      showToast(canControl ? '主机已授予远程控制权限' : '主机已切换为仅观看模式');
    } else if (msg.type === 'monitors') {
      populateMonitors(msg.monitors || [], parseInt(document.getElementById('monitorSelect').value, 10) || 0);
    } else if (msg.type === 'clipboard') {
      document.getElementById('clipTextarea').value = msg.text || '';
      showToast('已收到主机剪贴板内容');
    } else if (msg.type === 'file_list_changed') {
      if (!document.getElementById('fileModal').classList.contains('hidden')) {
        loadFileList();
      }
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
    var sel = document.getElementById('monitorSelect');
    sel.innerHTML = '';
    monitors.forEach(function(m) {
      var opt = document.createElement('option');
      opt.value = m.index;
      opt.textContent = m.name;
      if (m.index === selected) opt.selected = true;
      sel.appendChild(opt);
    });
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
      renderFrameBlob(blob);
    } else if (pktType === 2 && buf.byteLength > 7) {
      if (!audioOn) return;
      var sampleRate = view.getInt32(1, true);
      var channels = view.getUint8(5);
      playPcm16(buf, 7, sampleRate, channels);
    }
  }

  function renderFrameBlob(blob) {
    if (rendering) {
      pendingBlob = blob;
      return;
    }
    rendering = true;
    if (window.createImageBitmap) {
      createImageBitmap(blob).then(function(bmp) {
        if (canvas.width !== bmp.width || canvas.height !== bmp.height) {
          canvas.width = bmp.width;
          canvas.height = bmp.height;
        }
        ctx.drawImage(bmp, 0, 0);
        bmp.close();
        rendering = false;
        if (pendingBlob) {
          var next = pendingBlob; pendingBlob = null;
          renderFrameBlob(next);
        }
      }).catch(function() { rendering = false; });
    } else {
      var url = URL.createObjectURL(blob);
      var img = new Image();
      img.onload = function() {
        if (canvas.width !== img.width || canvas.height !== img.height) {
          canvas.width = img.width;
          canvas.height = img.height;
        }
        ctx.drawImage(img, 0, 0);
        URL.revokeObjectURL(url);
        rendering = false;
        if (pendingBlob) {
          var next = pendingBlob; pendingBlob = null;
          renderFrameBlob(next);
        }
      };
      img.onerror = function() { URL.revokeObjectURL(url); rendering = false; };
      img.src = url;
    }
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
    if (nextAudioTime < now || nextAudioTime > now + 0.35) {
      nextAudioTime = now + 0.04;
    }
    src.start(nextAudioTime);
    nextAudioTime += audioBuf.duration;
  }

  function updateAudioBtn() {
    document.getElementById('audioBtn').textContent = audioOn ? '🔊 音频: 开' : '🔇 音频: 关';
  }

  // Settings controls
  function pushSettings() {
    sendJson({
      type: 'settings',
      monitorIndex: parseInt(document.getElementById('monitorSelect').value, 10) || 0,
      quality: parseInt(document.getElementById('qualitySlider').value, 10) || 72,
      fps: parseInt(document.getElementById('fpsSlider').value, 10) || 25,
      scale: parseInt(document.getElementById('scaleSelect').value, 10) || 100,
      audio: audioOn
    });
  }
  document.getElementById('monitorSelect').onchange = pushSettings;
  document.getElementById('scaleSelect').onchange = pushSettings;
  document.getElementById('qualitySlider').oninput = function(e) {
    document.getElementById('qualityVal').textContent = e.target.value;
  };
  document.getElementById('qualitySlider').onchange = pushSettings;
  document.getElementById('fpsSlider').oninput = function(e) {
    document.getElementById('fpsVal').textContent = e.target.value;
  };
  document.getElementById('fpsSlider').onchange = pushSettings;
  document.getElementById('audioBtn').onclick = function() {
    audioOn = !audioOn;
    if (audioOn) initAudio();
    updateAudioBtn();
    pushSettings();
  };
  document.getElementById('shortcutSelect').onchange = function(e) {
    if (e.target.value && canControl) {
      sendJson({ type: 'shortcut', name: e.target.value });
      showToast('已发送快捷键');
    }
    e.target.value = '';
    canvas.focus();
  };
  document.getElementById('fsBtn').onclick = function() {
    if (!document.fullscreenElement) {
      document.documentElement.requestFullscreen().catch(function(){});
    } else {
      document.exitFullscreen().catch(function(){});
    }
  };
  document.getElementById('disconnectBtn').onclick = function() {
    if (ws) ws.close();
  };

  // Compact 5-byte binary mouse move / 9-byte mouse event / 4-byte key event (15x smaller than JSON)
  function sendBinaryMouseMove(nx, ny) {
    if (!ws || ws.readyState !== 1) return;
    var ux = Math.max(0, Math.min(65535, Math.round(nx * 65535)));
    var uy = Math.max(0, Math.min(65535, Math.round(ny * 65535)));
    binMoveBuf[0] = 3;
    binMoveBuf[1] = ux & 255;
    binMoveBuf[2] = (ux >> 8) & 255;
    binMoveBuf[3] = uy & 255;
    binMoveBuf[4] = (uy >> 8) & 255;
    ws.send(binMoveBuf);
  }

  function sendBinaryMouseEvent(actionCode, btnCode, nx, ny, delta) {
    if (!ws || ws.readyState !== 1) return;
    var ux = Math.max(0, Math.min(65535, Math.round(nx * 65535)));
    var uy = Math.max(0, Math.min(65535, Math.round(ny * 65535)));
    var sd = Math.max(-32768, Math.min(32767, delta | 0));
    binMouseEvtBuf[0] = 4;
    binMouseEvtBuf[1] = actionCode;
    binMouseEvtBuf[2] = btnCode;
    binMouseEvtBuf[3] = ux & 255;
    binMouseEvtBuf[4] = (ux >> 8) & 255;
    binMouseEvtBuf[5] = uy & 255;
    binMouseEvtBuf[6] = (uy >> 8) & 255;
    binMouseEvtBuf[7] = sd & 255;
    binMouseEvtBuf[8] = (sd >> 8) & 255;
    ws.send(binMouseEvtBuf);
  }

  function sendBinaryKey(vk, isDown) {
    if (!ws || ws.readyState !== 1) return;
    binKeyBuf[0] = 5;
    binKeyBuf[1] = isDown ? 1 : 0;
    binKeyBuf[2] = vk & 255;
    binKeyBuf[3] = (vk >> 8) & 255;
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
            var pm = pendingMove;
            pendingMove = null;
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

  // Mouse & Touch mapping
  function getNormPos(clientX, clientY) {
    var rect = canvas.getBoundingClientRect();
    var nx = (clientX - rect.left) / Math.max(1, rect.width);
    var ny = (clientY - rect.top) / Math.max(1, rect.height);
    if (nx < 0) nx = 0; if (nx > 1) nx = 1;
    if (ny < 0) ny = 0; if (ny > 1) ny = 1;
    return { x: nx, y: ny };
  }
  function mapBtnCode(b) { return b === 2 ? 1 : (b === 1 ? 2 : 0); }

  canvas.addEventListener('contextmenu', function(e) { e.preventDefault(); });
  canvas.addEventListener('pointerdown', function(e) {
    initAudio();
    canvas.focus();
    if (!canControl) return;
    e.preventDefault();
    clearPendingMove();
    var p = getNormPos(e.clientX, e.clientY);
    sendBinaryMouseEvent(1, mapBtnCode(e.button), p.x, p.y, 0);
  });
  canvas.addEventListener('pointerup', function(e) {
    if (!canControl) return;
    e.preventDefault();
    clearPendingMove();
    var p = getNormPos(e.clientX, e.clientY);
    sendBinaryMouseEvent(2, mapBtnCode(e.button), p.x, p.y, 0);
  });
  canvas.addEventListener('pointermove', function(e) {
    if (!canControl) return;
    queueMouseMove(getNormPos(e.clientX, e.clientY));
  });
  canvas.addEventListener('wheel', function(e) {
    if (!canControl) return;
    e.preventDefault();
    clearPendingMove();
    var p = getNormPos(e.clientX, e.clientY);
    var delta = e.deltaY < 0 ? 120 : -120;
    sendBinaryMouseEvent(3, 0, p.x, p.y, delta);
  }, { passive: false });

  // Keyboard VK Mapping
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

  function isModalOpen() {
    return !document.getElementById('clipModal').classList.contains('hidden') ||
           !document.getElementById('fileModal').classList.contains('hidden') ||
           !document.getElementById('loginView').classList.contains('hidden');
  }

  window.addEventListener('keydown', function(e) {
    if (!canControl || isModalOpen()) return;
    var vk = CODE_TO_VK[e.code] || e.keyCode;
    if (vk > 0) {
      e.preventDefault();
      sendBinaryKey(vk, true);
    }
  });
  window.addEventListener('keyup', function(e) {
    if (!canControl || isModalOpen()) return;
    var vk = CODE_TO_VK[e.code] || e.keyCode;
    if (vk > 0) {
      e.preventDefault();
      sendBinaryKey(vk, false);
    }
  });

  // Clipboard & Unicode Text Modal
  document.getElementById('clipBtn').onclick = function() {
    document.getElementById('clipModal').classList.remove('hidden');
    sendJson({ type: 'clipboard_get' });
  };
  document.getElementById('getClipBtn').onclick = function() {
    sendJson({ type: 'clipboard_get' });
  };
  document.getElementById('sendClipBtn').onclick = function() {
    var t = document.getElementById('clipTextarea').value;
    sendJson({ type: 'clipboard_set', text: t });
    showToast('已发送到主机剪贴板');
  };
  document.getElementById('typeTextBtn').onclick = function() {
    var t = document.getElementById('clipTextarea').value;
    if (!canControl) { showToast('当前为仅观看模式，无法输入'); return; }
    sendJson({ type: 'text', text: t });
    showToast('已将文本键入到主机光标处');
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

  // File Transfer Modal
  document.getElementById('fileBtn').onclick = function() {
    document.getElementById('fileModal').classList.remove('hidden');
    loadFileList();
  };
  document.getElementById('refreshFilesBtn').onclick = loadFileList;

  var dropZone = document.getElementById('dropZone');
  var fileInput = document.getElementById('fileInput');
  dropZone.onclick = function() { fileInput.click(); };
  dropZone.ondragover = function(e) { e.preventDefault(); dropZone.classList.add('drag'); };
  dropZone.ondragleave = function() { dropZone.classList.remove('drag'); };
  dropZone.ondrop = function(e) {
    e.preventDefault();
    dropZone.classList.remove('drag');
    if (e.dataTransfer.files && e.dataTransfer.files.length > 0) {
      uploadFilesSequentially(Array.from(e.dataTransfer.files));
    }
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
      st.classList.remove('hidden');
      pw.classList.remove('hidden');
      pf.style.width = '0%';

      var xhr = new XMLHttpRequest();
      xhr.open('POST', '/api/files/upload?name=' + encodeURIComponent(f.name) + '&token=' + encodeURIComponent(token));
      xhr.upload.onprogress = function(ev) {
        if (ev.lengthComputable) {
          pf.style.width = Math.round((ev.loaded / ev.total) * 100) + '%';
        }
      };
      xhr.onload = function() {
        if (xhr.status === 200) {
          showToast('上传成功: ' + f.name);
        } else {
          showToast('上传失败: ' + f.name);
        }
        next();
      };
      xhr.onerror = function() { showToast('上传网络错误: ' + f.name); next(); };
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
        listEl.innerHTML = '<div style=""color:var(--muted);font-size:13px;padding:18px;text-align:center;"">共享目录暂无文件，可拖拽上传</div>';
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
      listEl.innerHTML = '<div style=""color:#fca5a5;font-size:13px;padding:12px;"">获取文件列表失败: ' + esc(e.message) + '</div>';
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
