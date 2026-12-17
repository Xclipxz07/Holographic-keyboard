(function () {
  /* ============================================================
     DHAR // app.js
     Exact recreation of the reference video:
       - WAVE mode: concentric annular-sector arc rings on left +
         swept/angled wireframe QWERTY matrix on right
       - RADIAL mode: 360° concentric circular dial + Arc-Reactor
         core on left + crisp QWERTY + glowing Spacebar on right
       - 4 color themes: Blue, Green, Red, Dhar White/Red
       - Finger-slide along rings, deploy sweep animation, full
         Bluetooth / LAN / Local SendInput / Trackpad support
     ============================================================ */

  /* ── RIGHT-HAND QWERTY ROWS (4 clean rows + slim Spacebar strip) ── */
  const QWERTY_ROWS = [
    [
      { code:"Digit1", label:"1" }, { code:"Digit2", label:"2" },
      { code:"Digit3", label:"3" }, { code:"Digit4", label:"4" },
      { code:"Digit5", label:"5" }, { code:"Digit6", label:"6" },
      { code:"Digit7", label:"7" }, { code:"Digit8", label:"8" },
      { code:"Digit9", label:"9" }, { code:"Digit0", label:"0" },
      { code:"Backspace", label:"⌫", u:1.4, accent:true },
    ],
    [
      { code:"KeyQ", label:"Q" }, { code:"KeyW", label:"W" },
      { code:"KeyE", label:"E" }, { code:"KeyR", label:"R" },
      { code:"KeyT", label:"T" }, { code:"KeyY", label:"Y" },
      { code:"KeyU", label:"U" }, { code:"KeyI", label:"I" },
      { code:"KeyO", label:"O" }, { code:"KeyP", label:"P" },
    ],
    [
      { code:"KeyA", label:"A" }, { code:"KeyS", label:"S" },
      { code:"KeyD", label:"D" }, { code:"KeyF", label:"F" },
      { code:"KeyG", label:"G" }, { code:"KeyH", label:"H" },
      { code:"KeyJ", label:"J" }, { code:"KeyK", label:"K" },
      { code:"KeyL", label:"L" },
      { code:"Enter", label:"↩", u:1.5, accent:true },
    ],
    [
      { code:"ShiftLeft", label:"⇧", mod:"shift", u:1.35, accent:true },
      { code:"KeyZ", label:"Z" }, { code:"KeyX", label:"X" },
      { code:"KeyC", label:"C" }, { code:"KeyV", label:"V" },
      { code:"KeyB", label:"B" }, { code:"KeyN", label:"N" },
      { code:"KeyM", label:"M" }, { code:"Comma", label:"," },
      { code:"Period", label:"." }, { code:"Slash", label:"/" },
    ],
  ];

  const SPACE_KEY = { code:"Space", label:"", isSpace:true, accent:true };

  /* ── LEFT WAVE RINGS (innermost to outermost) ── */
  const WAVE_RINGS = [
    // Ring 0 (innermost)
    [
      { code:"Escape", label:"⎋", accent:true },
      { code:"Tab",    label:"⇥", accent:true },
      { code:"Delete", label:"⌫", accent:true },
    ],
    // Ring 1 (modifiers)
    [
      { code:"ControlLeft", label:"⌃", mod:"ctrl", accent:true },
      { code:"AltLeft",     label:"⌥", mod:"alt",  osRole:"alt", accent:true },
      { code:"MetaLeft",    label:"⌘", mod:"meta", osRole:"meta", accent:true },
      { code:"CapsLock",    label:"⇪", mod:"caps", accent:true },
    ],
    // Ring 2 (interactive 10-segment glowing arc scrubber)
    [
      { code:"F1",  label:"1" }, { code:"F2",  label:"2" },
      { code:"F3",  label:"3" }, { code:"F4",  label:"4" },
      { code:"F5",  label:"5" }, { code:"F6",  label:"6" },
      { code:"F7",  label:"7" }, { code:"F8",  label:"8" },
      { code:"F9",  label:"9" }, { code:"F10", label:"0" },
    ],
    // Ring 3 (brackets & punctuation)
    [
      { code:"Minus",        label:"-" }, { code:"Equal",        label:"=" },
      { code:"BracketLeft",  label:"[" }, { code:"BracketRight", label:"]" },
      { code:"Semicolon",    label:";" }, { code:"Quote",        label:"'" },
      { code:"Backslash",    label:"\\" },
    ],
    // Ring 4 (outermost macro/nav ring hugging QWERTY)
    [
      { macro:"copy",       label:"⧉", accent:true },
      { macro:"paste",      label:"⎘", accent:true },
      { macro:"undo",       label:"↺" },
      { code:"ArrowLeft",   label:"◀" },
      { code:"ArrowUp",     label:"▲" },
      { code:"ArrowDown",   label:"▼" },
      { code:"ArrowRight",  label:"▶" },
      { macro:"spotlight",  label:"⌕", accent:true },
    ],
  ];

  /* ── LEFT RADIAL 360 RINGS (innermost to outermost) ── */
  const RADIAL_RINGS = [
    // Ring 0 (inner 8)
    [
      { code:"Escape",      label:"ESC",  accent:true },
      { code:"Tab",         label:"TAB",  accent:true },
      { code:"CapsLock",    label:"CAPS", mod:"caps", accent:true },
      { code:"ControlLeft", label:"CTRL", mod:"ctrl", accent:true },
      { code:"AltLeft",     label:"ALT",  mod:"alt", osRole:"alt", accent:true },
      { code:"MetaLeft",    label:"CMD",  mod:"meta", osRole:"meta", accent:true },
      { code:"ShiftLeft",   label:"SHF",  mod:"shift", accent:true },
      { code:"Delete",      label:"DEL",  accent:true },
    ],
    // Ring 1 (middle 12 — numbers & symbols)
    [
      { code:"Digit1", label:"1" }, { code:"Digit2", label:"2" },
      { code:"Digit3", label:"3" }, { code:"Digit4", label:"4" },
      { code:"Digit5", label:"5" }, { code:"Digit6", label:"6" },
      { code:"Digit7", label:"7" }, { code:"Digit8", label:"8" },
      { code:"Digit9", label:"9" }, { code:"Digit0", label:"0" },
      { code:"Minus",  label:"-" }, { code:"Equal",  label:"=" },
    ],
    // Ring 2 (outer 16 — macros, nav, fn)
    [
      { macro:"copy",       label:"COPY",  accent:true },
      { macro:"paste",      label:"PASTE", accent:true },
      { macro:"undo",       label:"UNDO" },
      { macro:"cut",        label:"CUT" },
      { code:"ArrowUp",     label:"▲" },
      { code:"ArrowRight",  label:"▶" },
      { code:"ArrowDown",   label:"▼" },
      { code:"ArrowLeft",   label:"◀" },
      { code:"F1", label:"F1" }, { code:"F2", label:"F2" },
      { code:"F3", label:"F3" }, { code:"F4", label:"F4" },
      { code:"F5", label:"F5" },
      { macro:"spotlight",  label:"FIND",  accent:true },
      { macro:"switch",     label:"SWAP" },
      { macro:"screenshot", label:"SHOT" },
    ],
  ];

  /* ── STATE ── */
  let ws = null;
  let targetOs = "mac";
  let transport = "auto";
  let kbMode = "wave";        // "wave" | "radial"
  let txCount = 0;
  let bufText = "";
  let capsLock = false;
  let keyTimes = [];
  let sfxOn = true;
  let padOpen = false;
  let deployAnim = true;

  const mods = {
    shift: { mode: "off", heldPtrs: 0, lastTap: 0 },
    ctrl:  { mode: "off", heldPtrs: 0, lastTap: 0 },
    alt:   { mode: "off", heldPtrs: 0, lastTap: 0 },
    meta:  { mode: "off", heldPtrs: 0, lastTap: 0 },
  };

  const activePointers = new Map();
  const keyEls = new Map();        // code -> array of SVG <g> elements
  const sectorItems = [];          // { el, def, ri } for slide-scrubbing on rings

  /* ── DOM ── */
  const kbWrap    = document.getElementById("keyboard-wrap");
  const echoText  = document.getElementById("echo-text");
  const txEl      = document.getElementById("tx-count");
  const wpmEl     = document.getElementById("wpm-readout");
  const modStatus = document.getElementById("mod-status");
  const btDot     = document.getElementById("bt-dot");
  const btLabel   = document.getElementById("bt-label");
  const deckFrame = document.getElementById("deck-frame");
  const glassPad  = document.getElementById("glass-pad");

  /* ── AMBIENT CANVAS ── */
  const canvas = document.getElementById("ripple-canvas");
  const ctx    = canvas.getContext("2d");
  let W = 0, H = 0;
  const pulses = [];

  function resizeCanvas() {
    W = canvas.width  = window.innerWidth;
    H = canvas.height = window.innerHeight;
  }
  window.addEventListener("resize", () => { resizeCanvas(); buildKeyboard(false); });
  resizeCanvas();

  function dropRipple(x, y) {
    pulses.push({ x, y, r: 4, alpha: 0.55 });
  }

  function renderAmbient() {
    requestAnimationFrame(renderAmbient);
    ctx.clearRect(0, 0, W, H);

    // Subtle dark obsidian radial vignette
    const bg = ctx.createRadialGradient(W * 0.35, H * 0.55, 0, W * 0.5, H * 0.5, Math.max(W, H) * 0.75);
    bg.addColorStop(0, "rgba(18, 28, 48, 0.22)");
    bg.addColorStop(1, "rgba(0, 0, 0, 0)");
    ctx.fillStyle = bg;
    ctx.fillRect(0, 0, W, H);

    // Expanding touch rings
    for (let i = pulses.length - 1; i >= 0; i--) {
      const p = pulses[i];
      p.r += 3.2;
      p.alpha *= 0.92;
      ctx.beginPath();
      ctx.arc(p.x, p.y, p.r, 0, Math.PI * 2);
      ctx.strokeStyle = `rgba(120, 190, 255, ${p.alpha.toFixed(3)})`;
      ctx.lineWidth = 1.2;
      ctx.stroke();
      if (p.alpha < 0.02) pulses.splice(i, 1);
    }
  }
  requestAnimationFrame(renderAmbient);

  /* ── WEBSOCKET ── */
  function connectWs() {
    const proto = location.protocol === "https:" ? "wss:" : "ws:";
    ws = new WebSocket(proto + "//" + location.host + "/ws");
    ws.onopen  = () => { sendConfig(); if (sfxOn) DharAudio.playChime(); };
    ws.onclose = () => {
      btDot.className = "dot err";
      btLabel.textContent = "OFFLINE";
      setTimeout(connectWs, 1500);
    };
    ws.onmessage = (e) => {
      try { const d = JSON.parse(e.data); if (d.t === "status") applyStatus(d); } catch {}
    };
  }

  function sendMsg(o) {
    if (ws && ws.readyState === 1) ws.send(JSON.stringify(o));
  }
  function sendConfig() { sendMsg({ t: "config", os: targetOs, transport }); }

  function applyStatus(s) {
    document.getElementById("m-bt-state").textContent = s.btState || "—";
    document.getElementById("m-bt-mac").textContent   = s.btAddress || "—";
    const ips = s.lanIps && s.lanIps.length ? s.lanIps : ["127.0.0.1"];
    document.getElementById("m-lan").textContent = `ws://${ips[0]}:${s.httpPort||47200}/remote`;
    const cl = s.clients || [];
    document.getElementById("m-clients").textContent = cl.length
      ? cl.map(c => `${c.name} (${c.os})`).join(", ") : "None";
    const sel = document.getElementById("com-select");
    const ports = s.comPorts || [];
    sel.innerHTML = `<option value="">— None —</option>` + ports.map(p => `<option value="${p}">${p}</option>`).join("");
    if (s.serialPort) sel.value = s.serialPort;
    if (targetOs === "local" || transport === "local") {
      btDot.className = "dot ok"; btLabel.textContent = "LOCAL";
    } else if (cl.length > 0) {
      btDot.className = "dot ok"; btLabel.textContent = `LINKED (${cl.length})`;
    } else if (s.btAdvertising) {
      btDot.className = "dot"; btLabel.textContent = "BT READY";
    } else {
      btDot.className = "dot err"; btLabel.textContent = "BT OFF";
    }
  }

  function osLabel(def) {
    if (def.osRole === "meta") return { mac:"CMD", win:"WIN", linux:"SUP", local:"WIN" }[targetOs] || "CMD";
    if (def.osRole === "alt")  return targetOs === "mac" ? "OPT" : "ALT";
    return def.label;
  }

  /* ── SVG HELPERS ── */
  const SVG_NS = "http://www.w3.org/2000/svg";
  function svgEl(tag, attrs = {}) {
    const el = document.createElementNS(SVG_NS, tag);
    for (const [k, v] of Object.entries(attrs)) el.setAttribute(k, String(v));
    return el;
  }

  /* Annular sector path (angles in radians, standard screen coords: 0=right, -PI/2=up) */
  function annularSectorPath(cx, cy, rIn, rOut, a0, a1) {
    const x0 = cx + rOut * Math.cos(a0), y0 = cy + rOut * Math.sin(a0);
    const x1 = cx + rOut * Math.cos(a1), y1 = cy + rOut * Math.sin(a1);
    const x2 = cx + rIn  * Math.cos(a1), y2 = cy + rIn  * Math.sin(a1);
    const x3 = cx + rIn  * Math.cos(a0), y3 = cy + rIn  * Math.sin(a0);
    const large = Math.abs(a1 - a0) > Math.PI ? 1 : 0;
    const sweepOut = a1 > a0 ? 1 : 0;
    const sweepIn  = sweepOut ? 0 : 1;
    return [
      `M ${x0.toFixed(1)} ${y0.toFixed(1)}`,
      `A ${rOut.toFixed(1)} ${rOut.toFixed(1)} 0 ${large} ${sweepOut} ${x1.toFixed(1)} ${y1.toFixed(1)}`,
      `L ${x2.toFixed(1)} ${y2.toFixed(1)}`,
      `A ${rIn.toFixed(1)} ${rIn.toFixed(1)} 0 ${large} ${sweepIn} ${x3.toFixed(1)} ${y3.toFixed(1)}`,
      "Z"
    ].join(" ");
  }

  function registerKeyEl(code, el) {
    if (!code) return;
    if (!keyEls.has(code)) keyEls.set(code, []);
    keyEls.get(code).push(el);
  }

  /* ============================================================
     BUILD KEYBOARD (WAVE or RADIAL)
     ============================================================ */
  function buildKeyboard(withDeploy = deployAnim) {
    kbWrap.innerHTML = "";
    keyEls.clear();
    sectorItems.length = 0;

    deckFrame.classList.toggle("is-dial", kbMode === "radial");

    const rect = deckFrame.getBoundingClientRect();
    const SW = rect.width  || (window.innerWidth - 28);
    const SH = rect.height || (window.innerHeight - 70);

    const svg = svgEl("svg", {
      width: SW, height: SH,
      viewBox: `0 0 ${SW} ${SH}`,
      id: "dhar-svg",
      style: "width:100%;height:100%;display:block;touch-action:none;"
    });

    if (kbMode === "wave") {
      buildWaveMode(svg, SW, SH, withDeploy);
    } else {
      buildRadialMode(svg, SW, SH, withDeploy);
    }

    kbWrap.appendChild(svg);
    syncModVisuals();
  }

  /* Helper: render 4 curved-arc QWERTY rows + curved glowing Spacebar */
  function renderQwertyBlock(svg, SW, SH, getRowLeft, qRight, qTop, qBot, withDeploy) {
    const nRows = QWERTY_ROWS.length; // 4
    const rowGap = 5;
    const keyGap = 5;
    const safeRight = qRight - 8;
    const safeTop = qTop + 6;
    const safeBot = qBot - 22; // reserve room for downward arc sag on outer keys
    const spaceH = Math.max(18, Math.min(24, (safeBot - safeTop) * 0.11));
    const rowH = (safeBot - safeTop - spaceH - rowGap * nRows) / nRows;

    // Gentle upward-curving concentric arc center below the deck
    const midLeft = getRowLeft((safeTop + safeBot) / 2, 1) + 6;
    const arcCX = (midLeft + safeRight) / 2;
    const arcCY = SH * 2.75;

    function arcPlace(x, y) {
      const R = arcCY - y;
      const dx = x - arcCX;
      const theta = Math.asin(Math.max(-0.85, Math.min(0.85, dx / R)));
      return {
        x: arcCX + R * Math.sin(theta),
        y: arcCY - R * Math.cos(theta),
        rot: theta * (180 / Math.PI),
        theta,
        R
      };
    }

    QWERTY_ROWS.forEach((row, ri) => {
      const ry = safeTop + ri * (rowH + rowGap);
      const ryMid = ry + rowH / 2;
      const rowLeft = getRowLeft(ryMid, ri) + 6;
      const availW = safeRight - rowLeft;

      const totalU = row.reduce((s, k) => s + (k.u || 1), 0);
      const uW = (availW - keyGap * (row.length - 1)) / totalU;

      let curX = rowLeft;
      row.forEach((def, ki) => {
        const w = uW * (def.u || 1);
        const p = arcPlace(curX + w / 2, ryMid);
        const g = svgEl("g", {
          class: "dhar-key is-qwerty" + (def.accent ? " is-accent" : ""),
          transform: `translate(${p.x.toFixed(1)},${p.y.toFixed(1)}) rotate(${p.rot.toFixed(2)})`
        });
        if (withDeploy) {
          g.classList.add("deploying");
          g.style.animationDelay = `${(110 + ri * 40 + ki * 14)}ms`;
        }

        g.appendChild(svgEl("rect", {
          x: (-w / 2).toFixed(1), y: (-rowH / 2).toFixed(1),
          width: w.toFixed(1), height: rowH.toFixed(1),
          rx: 5, ry: 5, class: "key-shape"
        }));

        const txt = svgEl("text", {
          x: "0", y: "0",
          "text-anchor": "middle", "dominant-baseline": "central",
          "font-size": Math.max(9.5, Math.min(13.5, rowH * 0.30)).toFixed(1),
          class: "key-txt"
        });
        txt.textContent = osLabel(def);
        g.appendChild(txt);

        if (def.code) { g.dataset.code = def.code; registerKeyEl(def.code, g); }
        if (def.mod)  g.dataset.mod = def.mod;

        attachKeyEvents(g, def, ri, false);
        svg.appendChild(g);
        curX += w + keyGap;
      });
    });

    // Curved Spacebar arc strip at the bottom
    const syMid = safeTop + nRows * (rowH + rowGap) + spaceH / 2;
    const sLeft = getRowLeft(syMid, nRows) + 6;
    const pL = arcPlace(sLeft, syMid);
    const pR = arcPlace(safeRight, syMid);
    const sR = arcCY - syMid;
    const aL = -Math.PI / 2 + pL.theta;
    const aR = -Math.PI / 2 + pR.theta;

    const sg = svgEl("g", { class: "dhar-key is-qwerty is-accent" });
    if (withDeploy) {
      sg.classList.add("deploying");
      sg.style.animationDelay = "290ms";
    }
    sg.appendChild(svgEl("path", {
      d: annularSectorPath(arcCX, arcCY, sR - spaceH / 2, sR + spaceH / 2, aL, aR),
      class: "key-shape"
    }));
    // Glowing curved underline inside spacebar
    const lineR = sR - spaceH / 2 + 4;
    const lx0 = arcCX + lineR * Math.cos(aL + 0.03), ly0 = arcCY + lineR * Math.sin(aL + 0.03);
    const lx1 = arcCX + lineR * Math.cos(aR - 0.03), ly1 = arcCY + lineR * Math.sin(aR - 0.03);
    sg.appendChild(svgEl("path", {
      d: `M ${lx0.toFixed(1)} ${ly0.toFixed(1)} A ${lineR.toFixed(1)} ${lineR.toFixed(1)} 0 0 1 ${lx1.toFixed(1)} ${ly1.toFixed(1)}`,
      fill: "none", stroke: "var(--ring-accent)", "stroke-width": 2, "stroke-linecap": "round"
    }));
    sg.dataset.code = SPACE_KEY.code;
    registerKeyEl(SPACE_KEY.code, sg);
    attachKeyEvents(sg, SPACE_KEY, nRows, false);
    svg.appendChild(sg);
  }

  /* ── MODE 1: ARC WAVE + UNIFORM QWERTY (0:01–0:24 in video, upright) ── */
  function buildWaveMode(svg, SW, SH, withDeploy) {
    const pad = Math.min(SW, SH) * 0.04;

    // Quarter-circle fan radiating UP & RIGHT from BOTTOM-LEFT (right-side up!)
    const cx = SW * 0.035;
    const cy = SH * 0.94;

    const maxR = Math.min(SH * 0.88, SW * 0.39);
    const minR = maxR * 0.25;
    const nRings = WAVE_RINGS.length;
    const ringGap = 5;
    const ringThick = (maxR - minR - ringGap * (nRings - 1)) / nRings;

    // Sweep from UP (-87°) to RIGHT (-4°)
    const aStart = -Math.PI * 0.48;
    const aEnd   = -0.07;

    // Inner DIAL switcher button at fan origin (matches ARC button in DIAL mode)
    const dialBtn = svgEl("g", { class: "dhar-key is-accent", style: "cursor:pointer" });
    const btnR = minR * 0.72;
    dialBtn.appendChild(svgEl("path", {
      d: annularSectorPath(cx, cy, 4, btnR, aStart, aEnd),
      class: "key-shape"
    }));
    const midCoreA = (aStart + aEnd) / 2;
    const dtx = cx + btnR * 0.58 * Math.cos(midCoreA);
    const dty = cy + btnR * 0.58 * Math.sin(midCoreA);
    const dTxt = svgEl("text", {
      x: dtx.toFixed(1), y: dty.toFixed(1),
      "text-anchor": "middle", "dominant-baseline": "central",
      "font-size": Math.max(8, Math.min(11, btnR * 0.24)).toFixed(1),
      class: "key-txt"
    });
    dTxt.textContent = "DIAL";
    dialBtn.appendChild(dTxt);
    dialBtn.addEventListener("pointerdown", (e) => {
      e.preventDefault();
      dropRipple(e.clientX, e.clientY);
      if (sfxOn) DharAudio.playChime();
      setKbMode("radial");
    });
    svg.appendChild(dialBtn);

    // Build radial wedge sectors
    WAVE_RINGS.forEach((ring, ri) => {
      const rIn  = minR + ri * (ringThick + ringGap);
      const rOut = rIn + ringThick;
      const rMid = (rIn + rOut) / 2;
      const n = ring.length;
      const angGap = 0.018;
      const totalSpan = aEnd - aStart;
      const step = totalSpan / n;

      ring.forEach((def, ki) => {
        const s0 = aStart + ki * step + angGap * 0.5;
        const s1 = aStart + (ki + 1) * step - angGap * 0.5;
        const midA = (s0 + s1) / 2;

        const lit = (ri === 2 && (ki >= 2 && ki <= 5)) ? " is-lit" : "";
        const g = svgEl("g", { class: "dhar-key" + (def.accent ? " is-accent" : "") + lit });
        if (withDeploy) {
          g.classList.add("deploying");
          g.style.animationDelay = `${(ri * 45 + ki * 22)}ms`;
        }

        g.appendChild(svgEl("path", {
          d: annularSectorPath(cx, cy, rIn, rOut, s0, s1),
          class: "key-shape"
        }));

        const tx = cx + rMid * Math.cos(midA);
        const ty = cy + rMid * Math.sin(midA);
        const rotDeg = (midA + Math.PI / 2) * (180 / Math.PI);

        const txt = svgEl("text", {
          x: tx.toFixed(1),
          y: ty.toFixed(1),
          "text-anchor": "middle",
          "dominant-baseline": "central",
          "font-size": Math.max(8, Math.min(11.5, ringThick * 0.30)).toFixed(1),
          transform: `rotate(${rotDeg.toFixed(1)} ${tx.toFixed(1)} ${ty.toFixed(1)})`,
          class: "key-txt"
        });
        txt.textContent = osLabel(def);
        g.appendChild(txt);

        if (def.code) { g.dataset.code = def.code; registerKeyEl(def.code, g); }
        if (def.mod)  g.dataset.mod = def.mod;

        attachKeyEvents(g, def, ri, true);
        sectorItems.push({ el: g, def, ri });
        svg.appendChild(g);
      });
    });

    // Right side: Uniform-width 4-row QWERTY + slim Spacebar (subtle curve clearance)
    const qBaseLeft = Math.max(cx + maxR + 18, SW * 0.435);
    const qRight = SW - pad;
    const qTop = pad + 8;
    const qBot = SH - pad - 10;

    renderQwertyBlock(svg, SW, SH, (_ryMid, ri) => {
      // Subtle 5px progressive offset matching the video's clean grid
      return qBaseLeft - Math.min(ri, 3) * 5;
    }, qRight, qTop, qBot, withDeploy);

    // Bottom glowing accent underline across the deck
    svg.appendChild(svgEl("line", {
      x1: (qBaseLeft - 14).toFixed(1), y1: (SH - 6).toFixed(1),
      x2: (qRight - 6).toFixed(1), y2: (SH - 6).toFixed(1),
      stroke: "var(--ring-accent)", "stroke-width": 2, opacity: 0.8
    }));
  }

  /* ── MODE 2: RADIAL 360° DIAL + QWERTY (0:25–0:55 in video) ── */
  function buildRadialMode(svg, SW, SH, withDeploy) {
    const pad = Math.min(SW, SH) * 0.04;

    // Full-height circular dial on the left (fits inside deck with ticks & slider)
    const cx = SW * 0.205;
    const cy = SH * 0.50;
    const maxR = Math.min(SW * 0.185, SH * 0.41);
    const coreR = maxR * 0.22;
    const ringGap = 4;
    const nRings = RADIAL_RINGS.length;
    const ringThick = (maxR - coreR - 8 - ringGap * (nRings - 1)) / nRings;

    // Outer halo ring + degree ticks
    svg.appendChild(svgEl("circle", {
      cx, cy, r: (maxR + 5).toFixed(1),
      fill: "none", stroke: "var(--ring-accent)", "stroke-width": 1, opacity: 0.7
    }));
    for (let t = 0; t < 36; t++) {
      const a = (t / 36) * Math.PI * 2;
      const r0 = maxR + 6, r1 = maxR + (t % 3 === 0 ? 11 : 8);
      svg.appendChild(svgEl("line", {
        x1: (cx + r0 * Math.cos(a)).toFixed(1), y1: (cy + r0 * Math.sin(a)).toFixed(1),
        x2: (cx + r1 * Math.cos(a)).toFixed(1), y2: (cy + r1 * Math.sin(a)).toFixed(1),
        stroke: "var(--ring-accent)", "stroke-width": t % 3 === 0 ? 1.4 : 0.8, opacity: 0.65
      }));
    }

    // Center Arc Reactor core button (hollow glowing double-ring like 0:26–0:55 in video)
    const coreG = svgEl("g", { class: "dhar-key is-accent", style: "cursor:pointer" });
    coreG.appendChild(svgEl("circle", {
      cx, cy, r: coreR.toFixed(1),
      fill: "rgba(5, 7, 11, 0.96)",
      stroke: "var(--ring-accent)", "stroke-width": 2.4
    }));
    coreG.appendChild(svgEl("circle", {
      cx, cy, r: (coreR * 0.62).toFixed(1),
      fill: "none",
      stroke: "#ffffff", "stroke-width": 1.6, opacity: 0.85
    }));
    const coreTxt = svgEl("text", {
      x: cx, y: cy,
      "text-anchor": "middle", "dominant-baseline": "central",
      "font-size": Math.max(7.5, coreR * 0.28).toFixed(1),
      class: "key-txt"
    });
    coreTxt.textContent = "ARC";
    coreG.appendChild(coreTxt);
    coreG.addEventListener("pointerdown", (e) => {
      e.preventDefault();
      dropRipple(e.clientX, e.clientY);
      if (sfxOn) DharAudio.playChime();
      setKbMode("wave");
    });
    svg.appendChild(coreG);

    // 360° concentric sector rings + glowing ring separators
    RADIAL_RINGS.forEach((ring, ri) => {
      const rIn  = coreR + 6 + ri * (ringThick + ringGap);
      const rOut = rIn + ringThick;
      const rMid = (rIn + rOut) / 2;
      const n = ring.length;
      const step = (Math.PI * 2) / n;
      const angGap = 0.025;

      // Glowing ring separator
      svg.appendChild(svgEl("circle", {
        cx, cy, r: (rIn - 2).toFixed(1),
        fill: "none", stroke: "var(--ring-accent)", "stroke-width": 0.9, opacity: 0.55
      }));

      ring.forEach((def, ki) => {
        const s0 = -Math.PI / 2 + ki * step + angGap * 0.5;
        const s1 = -Math.PI / 2 + (ki + 1) * step - angGap * 0.5;
        const midA = (s0 + s1) / 2;

        const lit = (ri === 2 && (ki === 1 || ki === 2 || ki === 3)) ? " is-lit" : "";
        const g = svgEl("g", { class: "dhar-key" + (def.accent ? " is-accent" : "") + lit });
        if (withDeploy) {
          g.classList.add("deploying");
          g.style.animationDelay = `${(ri * 60 + ki * 18)}ms`;
        }

        g.appendChild(svgEl("path", {
          d: annularSectorPath(cx, cy, rIn, rOut, s0, s1),
          class: "key-shape"
        }));

        const tx = cx + rMid * Math.cos(midA);
        const ty = cy + rMid * Math.sin(midA);

        const txt = svgEl("text", {
          x: tx.toFixed(1), y: ty.toFixed(1),
          "text-anchor": "middle", "dominant-baseline": "central",
          "font-size": Math.max(8, Math.min(11.5, ringThick * 0.30)).toFixed(1),
          class: "key-txt"
        });
        txt.textContent = osLabel(def);
        g.appendChild(txt);

        if (def.code) { g.dataset.code = def.code; registerKeyEl(def.code, g); }
        if (def.mod)  g.dataset.mod = def.mod;

        attachKeyEvents(g, def, ri, true);
        sectorItems.push({ el: g, def, ri });
        svg.appendChild(g);
      });
    });

    // Curved interactive slider arc on the outer-right of the dial (0:26–0:55)
    const sliderR = maxR + 12;
    const slStart = -Math.PI * 0.34;
    const slEnd   =  Math.PI * 0.34;
    let sliderVal = 0.5;
    const slTrack = svgEl("path", {
      d: annularSectorPath(cx, cy, sliderR - 3, sliderR + 3, slStart, slEnd),
      fill: "rgba(255,255,255,0.08)", stroke: "var(--ring-accent)", "stroke-width": 1, opacity: 0.85,
      "pointer-events": "none"
    });
    const slFill = svgEl("path", {
      d: annularSectorPath(cx, cy, sliderR - 3, sliderR + 3, slStart, slStart + (slEnd - slStart) * sliderVal),
      fill: "var(--ring-accent)", "pointer-events": "none"
    });
    const slThumb = svgEl("circle", {
      cx: (cx + sliderR * Math.cos(slStart + (slEnd - slStart) * sliderVal)).toFixed(1),
      cy: (cy + sliderR * Math.sin(slStart + (slEnd - slStart) * sliderVal)).toFixed(1),
      r: "6", fill: "#ffffff", stroke: "var(--ring-accent)", "stroke-width": 2.2,
      "pointer-events": "none"
    });
    // Wide 28px invisible hit-target so touch & mouse dragging works effortlessly
    const slHit = svgEl("path", {
      d: annularSectorPath(cx, cy, sliderR - 14, sliderR + 14, slStart - 0.05, slEnd + 0.05),
      fill: "rgba(0,0,0,0)", stroke: "none",
      style: "cursor:pointer;touch-action:none;"
    });
    let slDragging = false;
    function updateDialSlider(clientX, clientY) {
      let px, py;
      try {
        const pt = svg.createSVGPoint();
        pt.x = clientX; pt.y = clientY;
        const local = pt.matrixTransform(svg.getScreenCTM().inverse());
        px = local.x - cx;
        py = local.y - cy;
      } catch {
        const r = svg.getBoundingClientRect();
        px = clientX - r.left - cx;
        py = clientY - r.top - cy;
      }
      let a = Math.atan2(py, px);
      a = Math.max(slStart, Math.min(slEnd, a));
      const newVal = (a - slStart) / (slEnd - slStart);
      const delta = Math.round((newVal - sliderVal) * 20);
      sliderVal = newVal;
      slFill.setAttribute("d", annularSectorPath(cx, cy, sliderR - 3, sliderR + 3, slStart, a));
      slThumb.setAttribute("cx", (cx + sliderR * Math.cos(a)).toFixed(1));
      slThumb.setAttribute("cy", (cy + sliderR * Math.sin(a)).toFixed(1));
      coreTxt.textContent = `${Math.round(sliderVal * 100)}%`;
      deckFrame.style.filter = `brightness(${(0.75 + sliderVal * 0.55).toFixed(2)})`;
      if (delta !== 0) sendMsg({ t: "mouse", action: "scroll", dx: 0, dy: delta * 15 });
    }
    slHit.addEventListener("pointerdown", (e) => {
      e.preventDefault(); e.stopPropagation();
      slDragging = true;
      try { slHit.setPointerCapture(e.pointerId); } catch {}
      updateDialSlider(e.clientX, e.clientY);
      if (sfxOn) DharAudio.playKeyTap("std", 2);
    });
    slHit.addEventListener("pointermove", (e) => {
      if (!slDragging) return;
      e.preventDefault(); e.stopPropagation();
      updateDialSlider(e.clientX, e.clientY);
    });
    const endSlider = (e) => {
      if (!slDragging) return;
      slDragging = false;
      e.stopPropagation();
      setTimeout(() => { coreTxt.textContent = "ARC"; }, 900);
    };
    slHit.addEventListener("pointerup", endSlider);
    slHit.addEventListener("pointercancel", endSlider);
    svg.appendChild(slTrack);
    svg.appendChild(slFill);
    svg.appendChild(slThumb);
    svg.appendChild(slHit);

    // Right side: Crisp 4-row QWERTY + slim Spacebar
    const qLeft  = Math.max(cx + maxR + 28, SW * 0.42);
    const qRight = SW - pad;
    const qTop   = pad + 8;
    const qBot   = SH - pad - 12;

    renderQwertyBlock(svg, SW, SH, () => qLeft, qRight, qTop, qBot, withDeploy);

    // Bottom red/accent HUD bar under QWERTY
    svg.appendChild(svgEl("line", {
      x1: (qLeft + 6).toFixed(1), y1: (SH - 7).toFixed(1),
      x2: (qRight - 6).toFixed(1), y2: (SH - 7).toFixed(1),
      stroke: "var(--ring-accent)", "stroke-width": 2.2, opacity: 0.85
    }));
  }

  /* ── POINTER EVENTS (supports tap, hold-repeat, mods, macros, and ring slide) ── */
  function attachKeyEvents(g, def, rowIdx, isRing) {
    g.addEventListener("pointerdown", (e) => {
      e.preventDefault();
      if (!isRing) { try { g.setPointerCapture(e.pointerId); } catch {} }

      dropRipple(e.clientX, e.clientY);
      apply3DTiltFromPoint(e.clientX, e.clientY, 0.55);

      if (def.macro) {
        g.classList.add("pressed");
        if (sfxOn) DharAudio.playKeyTap("mod", rowIdx);
        runMacro(def.macro);
        setTimeout(() => g.classList.remove("pressed"), 150);
        return;
      }

      const kind = def.mod ? "mod" : (def.code === "Enter" ? "enter" : (def.code === "Space" ? "space" : "std"));
      if (sfxOn) DharAudio.playKeyTap(kind, rowIdx);

      g.classList.add("pressed");
      activePointers.set(e.pointerId, {
        code: def.code, el: g, mod: def.mod || null, isRing,
        downAt: performance.now(), repeatTimer: null, repeatInterval: null
      });

      if (def.mod) {
        if (def.code === "CapsLock") { handleCaps(); return; }
        const st = mods[def.mod];
        st.heldPtrs++;
        if (st.mode === "off") sendKey("down", def.code);
        syncModVisuals();
        return;
      }

      fireKey(def);
      const entry = activePointers.get(e.pointerId);
      if (entry && !isRing) {
        entry.repeatTimer = setTimeout(() => {
          entry.repeatInterval = setInterval(() => fireKey(def, true), 65);
        }, 400);
      }
    });

    const up = (e) => {
      const entry = activePointers.get(e.pointerId);
      if (!entry) return;
      activePointers.delete(e.pointerId);
      if (entry.repeatTimer)    clearTimeout(entry.repeatTimer);
      if (entry.repeatInterval) clearInterval(entry.repeatInterval);
      entry.el.classList.remove("pressed");

      if (entry.mod) {
        const st = mods[entry.mod];
        st.heldPtrs = Math.max(0, st.heldPtrs - 1);
        const heldMs = performance.now() - entry.downAt;
        if (st.heldPtrs === 0) {
          if (heldMs < 270) {
            const now = performance.now();
            const isDouble = (now - st.lastTap) < 350;
            st.lastTap = now;
            if (st.mode === "off") st.mode = "armed";
            else if (st.mode === "armed") {
              st.mode = isDouble ? "locked" : "off";
              if (!isDouble) sendKey("up", def.code);
            } else if (st.mode === "locked") {
              st.mode = "off";
              sendKey("up", def.code);
            }
          } else if (st.mode === "off") {
            sendKey("up", def.code);
          }
        }
        syncModVisuals();
      }
    };
    g.addEventListener("pointerup", up);
    g.addEventListener("pointercancel", up);
  }

  function handleCaps() {
    capsLock = !capsLock;
    sendKey("tap", "CapsLock");
    syncModVisuals();
  }

  function fireKey(def, isRepeat = false) {
    sendKey("tap", def.code, def.label);
    updateBuffer(def);
    if (!isRepeat) releaseArmedMods();
  }

  function releaseArmedMods() {
    let changed = false;
    Object.keys(mods).forEach(g => {
      const st = mods[g];
      if (st.mode === "armed" && st.heldPtrs === 0) {
        const code = g === "shift" ? "ShiftLeft" : g === "ctrl" ? "ControlLeft" : g === "alt" ? "AltLeft" : "MetaLeft";
        st.mode = "off";
        sendKey("up", code);
        changed = true;
      }
    });
    if (changed) syncModVisuals();
  }

  function getModFlags() {
    return {
      shift: mods.shift.mode !== "off" || mods.shift.heldPtrs > 0,
      ctrl:  mods.ctrl.mode  !== "off" || mods.ctrl.heldPtrs  > 0,
      alt:   mods.alt.mode   !== "off" || mods.alt.heldPtrs   > 0,
      meta:  mods.meta.mode  !== "off" || mods.meta.heldPtrs  > 0,
    };
  }

  function sendKey(action, code, label) {
    const flags = getModFlags();
    sendMsg({ t: "key", action, code, key: label || code, mods: flags, os: targetOs });
    txCount++;
    txEl.textContent = String(txCount).padStart(4, "0");
  }

  function syncModVisuals() {
    const activePills = [];
    Object.keys(mods).forEach(g => {
      const st = mods[g];
      const active = st.mode !== "off" || st.heldPtrs > 0;
      if (active) activePills.push(g.toUpperCase() + (st.mode === "locked" ? " LOCK" : ""));

      keyEls.forEach((els) => {
        els.forEach((el) => {
          if (el.dataset.mod !== g) return;
          el.classList.toggle("armed",  st.mode === "armed");
          el.classList.toggle("locked", st.mode === "locked");
        });
      });
    });

    const capsEls = keyEls.get("CapsLock") || [];
    capsEls.forEach(el => el.classList.toggle("caps-on", capsLock));
    if (capsLock) activePills.push("CAPS");

    modStatus.innerHTML = activePills.map(p => `<span class="mod-pill">${p}</span>`).join("");
  }

  function updateBuffer(def) {
    const now = Date.now();
    keyTimes.push(now);
    keyTimes = keyTimes.filter(t => now - t < 10000);
    wpmEl.textContent = String(Math.round((keyTimes.length / 5) * 6)).padStart(2, "0");

    const flags = getModFlags();
    const shiftOn = flags.shift !== capsLock;

    if (def.code === "Backspace") bufText = bufText.slice(0, -1);
    else if (def.code === "Space") bufText += " ";
    else if (def.code === "Enter") bufText += " ↵ ";
    else if (def.code && def.code.startsWith("Key")) {
      bufText += shiftOn ? def.label.toUpperCase() : def.label.toLowerCase();
    } else if (def.label && def.label.length === 1) {
      bufText += def.label;
    }

    if (bufText.length > 60) bufText = bufText.slice(-60);
    echoText.textContent = bufText;
    echoText.classList.toggle("visible", bufText.length > 0);
    clearTimeout(echoText._fade);
    echoText._fade = setTimeout(() => echoText.classList.remove("visible"), 2600);
  }

  /* ── MACROS ── */
  const MACROS = {
    spotlight:  () => targetOs === "mac" ? [["MetaLeft","down"],["Space","tap"],["MetaLeft","up"]] : [["MetaLeft","tap"]],
    copy:       () => [[(targetOs==="mac"?"MetaLeft":"ControlLeft"),"down"],["KeyC","tap"],[(targetOs==="mac"?"MetaLeft":"ControlLeft"),"up"]],
    paste:      () => [[(targetOs==="mac"?"MetaLeft":"ControlLeft"),"down"],["KeyV","tap"],[(targetOs==="mac"?"MetaLeft":"ControlLeft"),"up"]],
    cut:        () => [[(targetOs==="mac"?"MetaLeft":"ControlLeft"),"down"],["KeyX","tap"],[(targetOs==="mac"?"MetaLeft":"ControlLeft"),"up"]],
    undo:       () => [[(targetOs==="mac"?"MetaLeft":"ControlLeft"),"down"],["KeyZ","tap"],[(targetOs==="mac"?"MetaLeft":"ControlLeft"),"up"]],
    switch:     () => [[(targetOs==="mac"?"MetaLeft":"AltLeft"),"down"],["Tab","tap"],[(targetOs==="mac"?"MetaLeft":"AltLeft"),"up"]],
    screenshot: () => targetOs === "mac"
      ? [["MetaLeft","down"],["ShiftLeft","down"],["Digit4","tap"],["ShiftLeft","up"],["MetaLeft","up"]]
      : [["MetaLeft","down"],["ShiftLeft","down"],["KeyS","tap"],["ShiftLeft","up"],["MetaLeft","up"]],
  };

  function runMacro(name) {
    const fn = MACROS[name];
    if (fn) fn().forEach(([code, action]) => sendKey(action, code));
  }

  /* ── TRACKPAD ── */
  const padArea = document.getElementById("pad-touch-area");
  const padXY   = document.getElementById("pad-xy");
  const padPtrs = new Map();
  let padMoved = false, padDownAt = 0;

  if (padArea) {
    padArea.addEventListener("pointerdown", e => {
      e.preventDefault();
      try { padArea.setPointerCapture(e.pointerId); } catch {}
      padPtrs.set(e.pointerId, { x: e.clientX, y: e.clientY });
      if (padPtrs.size === 1) { padMoved = false; padDownAt = performance.now(); }
      dropRipple(e.clientX, e.clientY);
    });

    padArea.addEventListener("pointermove", e => {
      const prev = padPtrs.get(e.pointerId); if (!prev) return;
      const dx = Math.round((e.clientX - prev.x) * 1.7);
      const dy = Math.round((e.clientY - prev.y) * 1.7);
      prev.x = e.clientX; prev.y = e.clientY;
      if (!dx && !dy) return;
      padMoved = true;
      padXY.textContent = `X${dx>=0?"+":""}${dx} Y${dy>=0?"+":""}${dy}`;
      if (padPtrs.size >= 2) sendMsg({ t:"mouse", action:"scroll", dx:0, dy });
      else sendMsg({ t:"mouse", action:"move", dx, dy });
    });

    const endPad = e => {
      if (!padPtrs.has(e.pointerId)) return;
      padPtrs.delete(e.pointerId);
      if (!padPtrs.size && !padMoved && performance.now() - padDownAt < 240) {
        sendMsg({ t:"mouse", action:"click", dx:0, dy:0 });
        if (sfxOn) DharAudio.playKeyTap("std", 1);
      }
    };
    padArea.addEventListener("pointerup", endPad);
    padArea.addEventListener("pointercancel", endPad);

    document.getElementById("pad-primary").addEventListener("pointerdown", e => {
      e.preventDefault();
      if (sfxOn) DharAudio.playKeyTap("std", 1);
      sendMsg({ t:"mouse", action:"click", dx:0, dy:0 });
    });
    document.getElementById("pad-secondary").addEventListener("pointerdown", e => {
      e.preventDefault();
      if (sfxOn) DharAudio.playKeyTap("mod", 1);
      sendMsg({ t:"mouse", action:"rclick", dx:0, dy:0 });
    });
  }

  /* ── HUD CONTROLS ── */
  function setKbMode(mode) {
    kbMode = mode;
    document.querySelectorAll(".micro-btn[data-kbmode]").forEach(x => x.classList.toggle("active", x.dataset.kbmode === mode));
    buildKeyboard(true);
  }

  document.querySelectorAll(".micro-btn[data-kbmode]").forEach(b => {
    b.addEventListener("pointerdown", e => {
      e.preventDefault();
      setKbMode(b.dataset.kbmode);
      if (sfxOn) DharAudio.playChime();
    });
  });

  document.querySelectorAll(".theme-dot[data-theme]").forEach(b => {
    b.addEventListener("pointerdown", e => {
      e.preventDefault();
      document.body.dataset.theme = b.dataset.theme;
      document.querySelectorAll(".theme-dot[data-theme]").forEach(x => x.classList.toggle("active", x === b));
      if (sfxOn) DharAudio.playKeyTap("mod", 0);
    });
  });

  document.querySelectorAll(".micro-btn[data-os]").forEach(b => {
    b.addEventListener("pointerdown", e => {
      e.preventDefault();
      targetOs = b.dataset.os;
      document.querySelectorAll(".micro-btn[data-os]").forEach(x => x.classList.toggle("active", x === b));
      buildKeyboard(false);
      sendConfig();
      if (sfxOn) DharAudio.playChime();
    });
  });

  document.querySelectorAll(".micro-btn[data-transport]").forEach(b => {
    b.addEventListener("click", () => {
      transport = b.dataset.transport;
      document.querySelectorAll(".micro-btn[data-transport]").forEach(x => x.classList.toggle("active", x === b));
      sendConfig();
    });
  });

  document.getElementById("com-select").addEventListener("change", e =>
    sendMsg({ t:"config", serialPort: e.target.value }));

  document.getElementById("btn-trackpad").addEventListener("pointerdown", e => {
    e.preventDefault();
    padOpen = !padOpen;
    glassPad.classList.toggle("hidden", !padOpen);
    e.target.classList.toggle("active", padOpen);
  });

  function toggleKeyboardOpen() {
    const collapsed = deckFrame.classList.toggle("is-collapsed");
    if (sfxOn) DharAudio.playChime();
    if (!collapsed) buildKeyboard(true);
  }

  document.getElementById("btn-deploy").addEventListener("pointerdown", e => {
    e.preventDefault();
    toggleKeyboardOpen();
  });

  document.getElementById("top-deploy-bar").addEventListener("pointerdown", e => {
    e.preventDefault();
    toggleKeyboardOpen();
  });

  document.getElementById("btn-sfx").addEventListener("pointerdown", e => {
    e.preventDefault();
    sfxOn = !sfxOn;
    e.target.style.opacity = sfxOn ? "1" : "0.45";
  });

  document.getElementById("btn-fs").addEventListener("click", () => {
    if (!document.fullscreenElement) document.documentElement.requestFullscreen().catch(()=>{});
    else document.exitFullscreen().catch(()=>{});
  });

  const modal = document.getElementById("glass-modal");
  document.getElementById("btn-link").addEventListener("click", () => modal.classList.remove("hidden"));
  document.getElementById("btn-modal-close").addEventListener("click", () => modal.classList.add("hidden"));
  document.getElementById("btn-enable-bt").addEventListener("click", () => sendMsg({ t:"enableBt" }));
  document.getElementById("btn-restart-bt").addEventListener("click", () => sendMsg({ t:"refreshBt" }));

  /* ── 3D PERSPECTIVE SWIPE TILT & RING SCRUBBER (0:50–0:55 in video) ── */
  let lastScrubEl = null;

  function apply3DTiltFromPoint(clientX, clientY, intensity = 1) {
    const r = deckFrame.getBoundingClientRect();
    if (!r.width || !r.height) return;
    const nx = ((clientX - r.left) / r.width) * 2 - 1;
    const ny = ((clientY - r.top) / r.height) * 2 - 1;
    const rotY = (nx * 11 * intensity).toFixed(2);
    const rotX = (-ny * 9 * intensity).toFixed(2);
    deckFrame.style.transform = `rotateX(${rotX}deg) rotateY(${rotY}deg) scale(0.992)`;
  }

  deckFrame.addEventListener("pointermove", (e) => {
    if (e.buttons > 0 || e.pointerType === "touch") {
      apply3DTiltFromPoint(e.clientX, e.clientY, 1.1);
      // Only scrub if the pointer started on a ring key
      const hasRingPtr = Array.from(activePointers.values()).some(p => p.isRing);
      if (hasRingPtr) {
        const hit = document.elementFromPoint(e.clientX, e.clientY);
        const sec = hit && hit.closest ? hit.closest(".dhar-key") : null;
        if (sec && sec !== lastScrubEl && sec.querySelector("path.key-shape")) {
          if (lastScrubEl) lastScrubEl.classList.remove("pressed");
          sec.classList.add("pressed");
          lastScrubEl = sec;
          if (sfxOn) DharAudio.playKeyTap("std", 2);
        }
      }
    }
  });

  deckFrame.addEventListener("dblclick", () => {
    deckFrame.style.transform = "rotateX(0deg) rotateY(0deg) scale(1)";
  });

  window.addEventListener("pointerup", () => {
    if (lastScrubEl) {
      lastScrubEl.classList.remove("pressed");
      lastScrubEl = null;
    }
  });

  /* ── BOOT ── */
  requestAnimationFrame(() => requestAnimationFrame(() => {
    buildKeyboard(true);
    connectWs();
  }));
})();
