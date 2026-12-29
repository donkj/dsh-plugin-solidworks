/**
 * SolidWorks — DSH client panel.
 *
 * Hand-written in the DSH browser module format (no build toolchain needed).
 * `client/client.js` is generated from this template by
 * `node scripts/build-client.mjs`; the template embeds the real drawing
 * exported by the plugin as a data URI so the sidebar page works offline.
 */
window.__ModuleLoader__.load({
  id: 'dsh-plugin-solidworks',
  factory(require) {
    const React = require('react');
    const h = React.createElement;
    const { useEffect, useRef, useState } = React;

    let createPortal;
    try {
      createPortal = require('react-dom')?.createPortal;
    } catch {
      /* react-dom is not required: the dialog falls back to inline rendering */
    }

    const PANEL_ID = 'solidworks';
    const NS = 'dsh-plugin-solidworks';
    const VERSION = '1.0.0';
    const EXAMPLE_IMAGE = '__SW_EXAMPLE_DATA_URI__';
    let layoutService;

    /* ------------------------------------------------------------- artwork */

    const SolidWorksMark = ({ size = 28 }) => h('svg', {
      width: size,
      height: size,
      viewBox: '0 0 32 32',
      'aria-hidden': true,
      style: { display: 'block', flex: 'none' },
    },
    h('defs', null,
      h('linearGradient', { id: 'sw-mark-bg', x1: 2, y1: 1, x2: 30, y2: 31, gradientUnits: 'userSpaceOnUse' },
        h('stop', { offset: '0%', stopColor: '#ffbf5a' }),
        h('stop', { offset: '48%', stopColor: '#f7781f' }),
        h('stop', { offset: '100%', stopColor: '#c62b0a' }))),
    h('rect', { width: 32, height: 32, rx: 8.5, fill: 'url(#sw-mark-bg)' }),
    h('path', {
      d: 'M16 5.6 26 11.4v11.2L16 28.4 6 22.6V11.4L16 5.6Z',
      fill: 'rgba(255,255,255,.14)',
      stroke: 'rgba(255,255,255,.97)',
      strokeWidth: 1.55,
      strokeLinejoin: 'round',
    }),
    h('path', {
      d: 'M6 11.4 16 17.2l10-5.8M16 17.2v11.1',
      fill: 'none',
      stroke: 'rgba(255,255,255,.94)',
      strokeWidth: 1.55,
      strokeLinejoin: 'round',
    }),
    h('circle', { cx: 16, cy: 17.2, r: 2.05, fill: '#fff' }),
    h('path', {
      d: 'M9.5 4.6c1-.6 2.4-.6 3.4 0',
      fill: 'none',
      stroke: 'rgba(255,255,255,.65)',
      strokeWidth: 1,
      strokeLinecap: 'round',
    }));

    const STROKES = {
      fill: 'none',
      stroke: 'currentColor',
      strokeWidth: 1.8,
      strokeLinecap: 'round',
      strokeLinejoin: 'round',
    };

    const GLYPHS = {
      arrowRight: ['M4 12h15', 'M13 6l6 6-6 6'],
      arrowUpRight: ['M7 17 17 7', 'M8 7h9v9'],
      image: ['M4 5h16v14H4z', 'M4 16l4.5-4.5 4 4 2.5-2.5L20 18', 'M8.6 9.2a1.1 1.1 0 1 0 0 .01'],
      copy: ['M9 9h10v11H9z', 'M15 9V4H5v11h4'],
      check: ['M5 12.5l4.5 4.5L19 7.5'],
      close: ['M6 6l12 12M18 6 6 18'],
      download: ['M12 4v11', 'M7.5 10.5 12 15l4.5-4.5', 'M5 19h14'],
      chat: ['M4.5 5.5h15v11h-8l-4.5 3.4v-3.4H4.5z', 'M8 9.5h8M8 12.8h5'],
      cube: ['M12 3 3.5 7.8v8.4L12 21l8.5-4.8V7.8L12 3Z', 'M3.5 7.8 12 12.6l8.5-4.8', 'M12 12.6V21'],
      drawing: ['M6 3h8.5L19 7.5V21H6z', 'M14.5 3v4.5H19', 'M9 12h7M9 16h5'],
      expand: ['M9 4H4v5M15 4h5v5M9 20H4v-5M15 20h5v-5'],
      spark: ['M12 3l1.7 5.3L19 10l-5.3 1.7L12 17l-1.7-5.3L5 10l5.3-1.7L12 3Z', 'M19 16l.7 2.3L22 19l-2.3.7L19 22l-.7-2.3L16 19l2.3-.7L19 16Z'],
    };

    const Glyph = ({ name, size = 20 }) => h('svg', {
      width: size,
      height: size,
      viewBox: '0 0 24 24',
      'aria-hidden': true,
      ...STROKES,
    }, (GLYPHS[name] || []).map((d, i) => h('path', { key: i, d })));

    /* --------------------------------------------------------------- content */

    const STEPS = [
      {
        no: '01',
        icon: 'chat',
        title: '用中文说出你的设计',
        text: '描述零件的外形尺寸、孔位、台阶和特征。就像把需求讲给一位工程师听，不必学习任何 CAD 脚本。',
        tags: ['自然语言', '尺寸与特征'],
      },
      {
        no: '02',
        icon: 'cube',
        title: 'DeepSeek 调度本机 SOLIDWORKS',
        text: 'DSH 会自动规划步骤并调用 solidworks 工具：新建零件、拉伸凸台与切除、旋转、圆角、倒角或抽壳，每一步都真实重建。',
        tags: ['add_boss', 'add_cut', 'revolve', 'add_fillet'],
      },
      {
        no: '03',
        icon: 'drawing',
        title: '原生零件 + 工程图，一次交付',
        text: '保存可继续编辑的 SLDPRT，自动创建带 GB 图框的 SLDDRW 工程图，并导出 PNG 与 PDF 供预览、打印和分享。',
        tags: ['SLDPRT', 'SLDDRW', 'PNG / PDF'],
      },
    ];

    const EXAMPLES = [
      {
        id: 'mounting-plate',
        no: '01',
        tone: 'orange',
        tag: '入门 · 板类',
        title: '四孔安装板',
        desc: '一块带中心大孔和四角安装孔的经典安装板，适合第一次体验从建模到出图的完整流程。',
        meta: '拉伸凸台 · 通孔切除 · 工程图',
        prompt: '用 solidworks 做一块四孔安装板：外形 100×60×8 mm，中心一个 Ø30 mm 通孔，四个 Ø6 mm 通孔按 ±40×±20 mm 布置。保存为 .sldprt，并生成 A4 工程图，导出 PNG 和 PDF。',
      },
      {
        id: 'stepped-flange',
        no: '02',
        tone: 'blue',
        tag: '进阶 · 盘类',
        title: '阶梯法兰盘',
        desc: '圆盘加同心凸台，再加一道轴向通孔。用几个简单的拉伸与切除，就能做出有层次感的机械零件。',
        meta: '多级凸台 · 同轴通孔 · 工程图',
        prompt: '用 solidworks 做一个阶梯法兰盘：先拉伸 Ø90×12 mm 的圆盘，再同轴向上拉伸 Ø54 mm 的凸台至总高 18 mm，中心切一个 Ø20 mm 通孔。保存为 .sldprt 并生成工程图。',
      },
      {
        id: 'hex-nut',
        no: '03',
        tone: 'teal',
        tag: '进阶 · 六边形',
        title: '六角螺母毛坯',
        desc: '正六边形轮廓配合中心通孔与倒角，演示多边形草图、孔特征和倒角的组合用法。',
        meta: '多边形轮廓 · 通孔 · 倒角',
        prompt: '用 solidworks 做一个六角螺母毛坯：正六边形外形，对边宽 50 mm、厚 20 mm，中心切一个 Ø22 mm 通孔，外缘倒角 2 mm。保存为 .sldprt 并生成工程图。',
      },
    ];

    const TOOLKIT = [
      {
        title: '草图与轮廓',
        hint: '“形状”参数支持',
        color: '#f05a14',
        items: ['rectangle', 'square', 'circle', 'slot', 'polygon'],
      },
      {
        title: '实体特征',
        hint: '建模命令',
        color: '#2563eb',
        items: ['add_boss', 'add_cut', 'revolve', 'add_fillet', 'add_chamfer', 'shell'],
      },
      {
        title: '工程图与导出',
        hint: '图纸交付',
        color: '#0d9488',
        items: ['save_part', 'make_drawing', 'set_view', 'PNG / PDF'],
      },
      {
        title: '本机文档',
        hint: '检查与管理',
        color: '#7c3aed',
        items: ['ping', 'list_documents', 'inspect_document', 'model_view_names', 'close_document'],
      },
    ];

    /* ------------------------------------------------------------ clipboard */

    async function copyText(text) {
      try {
        if (navigator.clipboard && typeof navigator.clipboard.writeText === 'function') {
          await navigator.clipboard.writeText(text);
          return true;
        }
      } catch {
        /* permission can be denied in embedded views; fall through */
      }
      try {
        const area = document.createElement('textarea');
        area.value = text;
        area.setAttribute('readonly', '');
        area.style.position = 'fixed';
        area.style.opacity = '0';
        area.style.pointerEvents = 'none';
        (document.body || document.documentElement).appendChild(area);
        area.select();
        const ok = typeof document.execCommand === 'function' && document.execCommand('copy');
        area.remove();
        return Boolean(ok);
      } catch {
        return false;
      }
    }

    function goToConversation() {
      const layout = layoutService;
      if (layout && typeof layout.selectPanel === 'function') {
        try {
          if (layout.panelInfo?.getSnapshot?.()?.activePanelId === PANEL_ID) layout.selectPanel(null);
          else layout.selectPanel(null);
          return;
        } catch {
          /* fall through */
        }
      }
      try {
        window.history.back();
      } catch {
        /* nothing else to try */
      }
    }

    /* ----------------------------------------------------------------- CSS */

    const CSS = `
      .sw-page,.sw-modal{
        --sw-ink:var(--dsw-alias-label-primary,#142033);
        --sw-ink-2:var(--dsw-alias-label-secondary,#526176);
        --sw-ink-3:var(--dsw-alias-label-tertiary,#8491a3);
        --sw-card:var(--dsw-alias-bg-layer-1,#ffffff);
        --sw-line:var(--dsw-alias-border-l2,rgba(17,36,61,.12));
        --sw-line-soft:var(--dsw-alias-border-l1,rgba(17,36,61,.07));
        --sw-hover:var(--dsw-alias-interactive-bg-hover,rgba(23,56,102,.055));
        --sw-code-bg:#f6f8fb;
        --sw-accent:#f05a14;
        --sw-accent-soft:#fff1e7;
        --sw-green:#128a3e;
        --sw-page-bg:var(--dsw-alias-bg-layer-0,var(--dsw-alias-bg-base,#f3f5f8));
        --sw-shadow:0 14px 34px rgba(23,43,77,.09),0 1px 2px rgba(23,43,77,.05);
      }
      body[data-ds-dark-theme] .sw-page,body[data-ds-dark-theme] .sw-modal{
        --sw-ink:#edf2f9;
        --sw-ink-2:#a6b4c8;
        --sw-ink-3:#78889d;
        --sw-card:var(--dsw-alias-bg-layer-1,#1b1e25);
        --sw-line:rgba(255,255,255,.11);
        --sw-line-soft:rgba(255,255,255,.065);
        --sw-hover:rgba(255,255,255,.06);
        --sw-code-bg:rgba(255,255,255,.035);
        --sw-accent-soft:rgba(240,90,20,.14);
        --sw-green:#4ade80;
        --sw-page-bg:#14161b;
        --sw-shadow:0 16px 40px rgba(0,0,0,.35),0 0 0 1px rgba(255,255,255,.025);
      }
      .sw-page *,.sw-modal *{box-sizing:border-box}
      .sw-page{
        position:relative;height:100%;overflow-y:auto;overflow-x:hidden;
        color:var(--sw-ink);font-size:14px;line-height:1.55;
        font-family:"Segoe UI Variable Text","Segoe UI","PingFang SC","Microsoft YaHei UI","Microsoft YaHei",system-ui,sans-serif;
        background:
          radial-gradient(760px 380px at 94% -6%,rgba(255,128,38,.15),transparent 66%),
          radial-gradient(700px 390px at -8% 4%,rgba(32,112,234,.11),transparent 65%),
          var(--sw-page-bg);
        -webkit-font-smoothing:antialiased;text-rendering:optimizeLegibility;
      }
      .sw-page::-webkit-scrollbar,.sw-modal::-webkit-scrollbar{width:10px;height:10px}
      .sw-page::-webkit-scrollbar-thumb,.sw-modal::-webkit-scrollbar-thumb{background:var(--sw-line);border-radius:999px;border:2px solid transparent;background-clip:padding-box}
      .sw-container{max-width:1120px;margin:0 auto;padding:26px clamp(18px,3.6vw,42px) 46px}
      .sw-topbar{display:flex;align-items:center;justify-content:space-between;gap:12px;flex-wrap:wrap;margin-bottom:20px}
      .sw-brand{display:flex;align-items:center;gap:10px;min-width:0}
      .sw-brand-name{font-size:17px;font-weight:700;letter-spacing:-.02em;color:var(--sw-ink)}
      .sw-brand-divider{width:1px;height:16px;background:var(--sw-line);margin:0 2px}
      .sw-brand-sub{font-size:12px;font-weight:500;letter-spacing:.06em;color:var(--sw-ink-2)}
      .sw-status{display:inline-flex;align-items:center;gap:7px;padding:6px 11px;border-radius:999px;border:1px solid var(--sw-line-soft);background:var(--sw-card);color:var(--sw-ink-2);font-size:12px;line-height:1.4;box-shadow:0 1px 2px rgba(20,40,70,.04)}
      .sw-status-dot{width:7px;height:7px;border-radius:50%;background:#22c55e;box-shadow:0 0 0 3px rgba(34,197,94,.16);animation:sw-pulse 2.8s ease-in-out infinite}

      .sw-hero{position:relative;isolation:isolate;overflow:hidden;display:flex;flex-wrap:wrap;align-items:center;gap:clamp(22px,3.4vw,46px);border-radius:24px;padding:clamp(26px,3.5vw,46px);border:1px solid rgba(255,255,255,.09);background:#0c1625;color:#fff;box-shadow:0 24px 58px rgba(8,22,42,.26)}
      .sw-hero::before{content:"";position:absolute;inset:0;z-index:-2;background:radial-gradient(520px 290px at 88% 15%,rgba(255,132,45,.32),transparent 68%),radial-gradient(560px 330px at 4% 100%,rgba(24,104,224,.34),transparent 68%),linear-gradient(135deg,#0e1c30 0%,#0a1320 54%,#111d2d 100%)}
      .sw-hero::after{content:"";position:absolute;inset:0;z-index:-1;pointer-events:none;background-image:linear-gradient(rgba(255,255,255,.04) 1px,transparent 1px),linear-gradient(90deg,rgba(255,255,255,.04) 1px,transparent 1px);background-size:36px 36px;-webkit-mask-image:linear-gradient(to bottom,rgba(0,0,0,.9),transparent 88%);mask-image:linear-gradient(to bottom,rgba(0,0,0,.9),transparent 88%)}
      .sw-hero-copy{flex:1 1 360px;min-width:0}
      .sw-eyebrow{display:inline-flex;align-items:center;gap:7px;padding:6px 12px;border-radius:999px;background:rgba(255,146,55,.11);border:1px solid rgba(255,158,79,.25);color:#ffc489;font-size:11px;font-weight:700;letter-spacing:.13em;line-height:1.3;text-transform:uppercase}
      .sw-hero h1{margin:19px 0 15px;color:#f8fbff;font-size:clamp(38px,4.7vw,60px);font-weight:800;line-height:1.1;letter-spacing:-.045em}
      .sw-hero h1 span{display:block;color:#ffa34a;background:linear-gradient(100deg,#ffe0b1 0%,#ffb15c 42%,#ff7b1c 100%);-webkit-background-clip:text;background-clip:text;-webkit-text-fill-color:transparent}
      .sw-hero-lead{margin:0 0 25px;max-width:550px;color:#bdcada;font-size:14.5px;line-height:1.82}
      .sw-hero-actions{display:flex;flex-wrap:wrap;gap:10px;margin-bottom:25px}
      .sw-btn{appearance:none;border:1px solid transparent;border-radius:12px;height:42px;padding:0 17px;display:inline-flex;align-items:center;justify-content:center;gap:8px;font:inherit;font-size:13.5px;font-weight:600;line-height:1;cursor:pointer;text-decoration:none;white-space:nowrap;transition:transform .18s ease,box-shadow .18s ease,background .18s ease,border-color .18s ease,color .18s ease}
      .sw-btn:focus-visible,.sw-sheet-button:focus-visible,.sw-copy:focus-visible,.sw-modal-close:focus-visible{outline:2px solid #ffad5e;outline-offset:3px}
      .sw-btn-primary{background:linear-gradient(135deg,#ff8b2d,#f05a14);color:#fff;box-shadow:0 9px 24px rgba(240,90,20,.34),inset 0 1px 0 rgba(255,255,255,.28)}
      .sw-btn-primary:hover{transform:translateY(-2px);box-shadow:0 13px 29px rgba(240,90,20,.42),inset 0 1px 0 rgba(255,255,255,.28)}
      .sw-btn-ghost{background:rgba(255,255,255,.07);border-color:rgba(255,255,255,.16);color:#e8eff9}
      .sw-btn-ghost:hover{background:rgba(255,255,255,.12)}
      .sw-btn-soft{background:var(--sw-hover);border-color:var(--sw-line);color:var(--sw-ink)}
      .sw-btn-soft:hover{background:color-mix(in srgb,var(--sw-hover) 70%,var(--sw-ink) 8%)}
      .sw-proof{display:flex;flex-wrap:wrap;row-gap:14px;margin:0;padding:18px 0 0;list-style:none;border-top:1px solid rgba(255,255,255,.1)}
      .sw-proof li{display:flex;flex-direction:column;gap:2px;padding:0 20px;border-left:1px solid rgba(255,255,255,.1)}
      .sw-proof li:first-child{padding-left:0;border-left:0}
      .sw-proof strong{color:#eef4fb;font-size:13px;font-weight:650;letter-spacing:.01em}
      .sw-proof span{color:#8fa2b9;font-size:11.5px;letter-spacing:.01em}
      .sw-art{position:relative;flex:1 1 280px;max-width:440px;min-width:0;margin-left:auto;padding:12px 4px 48px}
      .sw-sheet-button{display:block;width:100%;padding:0;border:0;background:none;color:inherit;text-align:left;cursor:zoom-in;transition:transform .28s cubic-bezier(.2,.8,.2,1)}
      .sw-sheet-button:hover{transform:translateY(-4px)}
      .sw-sheet{overflow:hidden;border-radius:12px;background:#fff;box-shadow:0 28px 58px rgba(0,0,0,.45),0 0 0 1px rgba(255,255,255,.16);transform:rotate(-1.4deg);transition:transform .28s cubic-bezier(.2,.8,.2,1)}
      .sw-sheet-button:hover .sw-sheet{transform:rotate(0deg)}
      .sw-sheet img{display:block;width:100%;height:auto;aspect-ratio:1600 / 1100;object-fit:cover;background:#fff}
      .sw-sheet-caption{display:flex;align-items:center;justify-content:space-between;gap:10px;padding:9px 12px;border-top:1px solid #e8edf3;background:#fff;color:#2f4159;font-size:11px;font-weight:650;line-height:1.3}
      .sw-sheet-caption span:last-child{color:#8494a8;font-weight:500}
      .sw-float{position:absolute;z-index:2;display:inline-flex;align-items:center;gap:6px;padding:7px 10px;border-radius:9px;background:rgba(13,26,43,.84);border:1px solid rgba(255,255,255,.17);-webkit-backdrop-filter:blur(10px);backdrop-filter:blur(10px);color:#eaf2fd;font-size:11px;font-weight:600;line-height:1.2;box-shadow:0 9px 25px rgba(0,0,0,.27)}
      .sw-float-a{top:0;right:-3px;animation:sw-float 5.6s ease-in-out infinite}
      .sw-float-b{bottom:0;left:-5px;animation:sw-float 6.4s ease-in-out infinite reverse}
      .sw-art-note{display:flex;align-items:center;justify-content:center;gap:6px;margin-top:13px;color:#91a4bc;font-size:11.5px;text-align:center}

      .sw-section{margin-top:40px}
      .sw-section-head{display:flex;flex-wrap:wrap;align-items:flex-end;justify-content:space-between;gap:10px 24px;margin-bottom:17px}
      .sw-kicker{display:block;margin-bottom:6px;color:var(--sw-accent);font-size:10.5px;font-weight:750;letter-spacing:.18em;line-height:1.3;text-transform:uppercase}
      .sw-section-head h2{margin:0;color:var(--sw-ink);font-size:22px;font-weight:750;letter-spacing:-.025em;line-height:1.3}
      .sw-section-desc{margin:0;max-width:470px;color:var(--sw-ink-2);font-size:13px;line-height:1.7}
      .sw-steps{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,248px),1fr));gap:15px}
      .sw-step{position:relative;overflow:hidden;display:flex;flex-direction:column;padding:20px 20px 18px;border-radius:17px;border:1px solid var(--sw-line-soft);background:var(--sw-card);transition:transform .2s ease,box-shadow .2s ease,border-color .2s ease}
      .sw-step:hover{transform:translateY(-3px);border-color:var(--sw-line);box-shadow:var(--sw-shadow)}
      .sw-step::after{content:attr(data-step);position:absolute;right:16px;top:7px;color:var(--sw-accent);font-size:44px;font-weight:800;letter-spacing:-.05em;line-height:1;opacity:.075;pointer-events:none;font-variant-numeric:tabular-nums}
      .sw-step-icon{display:grid;place-items:center;width:38px;height:38px;margin-bottom:15px;border-radius:11px;background:var(--sw-accent-soft);color:var(--sw-accent)}
      .sw-step h3{margin:0 0 7px;color:var(--sw-ink);font-size:15.5px;font-weight:650;letter-spacing:-.01em;line-height:1.45}
      .sw-step p{flex:1;margin:0;color:var(--sw-ink-2);font-size:13px;line-height:1.78}
      .sw-chip-row{display:flex;flex-wrap:wrap;gap:6px;margin-top:14px}
      .sw-mini{display:inline-flex;align-items:center;padding:3px 7px;border-radius:6px;border:1px solid var(--sw-line-soft);background:var(--sw-hover);color:var(--sw-ink-2);font-family:ui-monospace,SFMono-Regular,"Cascadia Code",Consolas,monospace;font-size:10.5px;line-height:1.5}

      .sw-examples{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,272px),1fr));gap:15px}
      .sw-example{display:flex;flex-direction:column;min-width:0;padding:20px;border-radius:18px;border:1px solid var(--sw-line-soft);background:var(--sw-card);transition:transform .2s ease,box-shadow .2s ease,border-color .2s ease}
      .sw-example:hover{transform:translateY(-3px);border-color:var(--sw-line);box-shadow:var(--sw-shadow)}
      .sw-example-head{display:flex;align-items:center;justify-content:space-between;gap:10px;margin-bottom:14px}
      .sw-example-no{display:grid;place-items:center;width:34px;height:34px;border-radius:10px;font-size:11.5px;font-weight:750;letter-spacing:.03em;font-variant-numeric:tabular-nums}
      .sw-tone-orange .sw-example-no{background:var(--sw-accent-soft);color:#e35310}
      .sw-tone-blue .sw-example-no{background:rgba(37,99,235,.11);color:#2563eb}
      .sw-tone-teal .sw-example-no{background:rgba(13,148,136,.12);color:#0d9488}
      body[data-ds-dark-theme] .sw-tone-orange .sw-example-no{color:#ffab73}
      body[data-ds-dark-theme] .sw-tone-blue .sw-example-no{color:#8bb8ff}
      body[data-ds-dark-theme] .sw-tone-teal .sw-example-no{color:#5eead4}
      .sw-tag{padding:4px 8px;border-radius:999px;border:1px solid var(--sw-line-soft);background:var(--sw-hover);color:var(--sw-ink-2);font-size:10.5px;font-weight:600;letter-spacing:.02em;line-height:1.4;white-space:nowrap}
      .sw-example h3{margin:0 0 7px;color:var(--sw-ink);font-size:17px;font-weight:700;letter-spacing:-.015em;line-height:1.4}
      .sw-example>p{flex:0 0 auto;margin:0 0 15px;color:var(--sw-ink-2);font-size:13px;line-height:1.75}
      .sw-prompt{flex:1;margin:0;padding:12px 13px;border-radius:11px;border:1px solid var(--sw-line-soft);background:var(--sw-code-bg);color:var(--sw-ink-2);font-family:ui-monospace,SFMono-Regular,"Cascadia Code",Consolas,"Microsoft YaHei",monospace;font-size:11.8px;line-height:1.78;white-space:pre-wrap;word-break:break-word;user-select:text}
      .sw-example-foot{display:flex;align-items:center;justify-content:space-between;gap:10px;flex-wrap:wrap;margin-top:14px}
      .sw-meta{display:inline-flex;align-items:center;gap:6px;color:var(--sw-ink-3);font-size:11.5px;line-height:1.5}
      .sw-meta-dot{width:4px;height:4px;border-radius:50%;background:var(--sw-ink-3);flex:none}
      .sw-copy{appearance:none;display:inline-flex;align-items:center;justify-content:center;gap:6px;height:32px;padding:0 12px;border-radius:9px;border:1px solid var(--sw-line);background:var(--sw-card);color:var(--sw-ink);font:inherit;font-size:12px;font-weight:600;line-height:1;cursor:pointer;white-space:nowrap;transition:background .16s ease,color .16s ease,border-color .16s ease,transform .16s ease}
      .sw-copy:hover{background:var(--sw-hover);border-color:color-mix(in srgb,var(--sw-accent) 46%,var(--sw-line));color:var(--sw-accent);transform:translateY(-1px)}
      .sw-copy[data-done="true"]{border-color:rgba(22,163,74,.4);color:var(--sw-green);background:rgba(22,163,74,.08)}
      .sw-copy[data-done="failed"]{border-color:rgba(220,38,38,.45);color:#dc2626}

      .sw-tools{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,220px),1fr));gap:12px}
      .sw-tool{padding:16px;border-radius:15px;border:1px solid var(--sw-line-soft);background:var(--sw-card)}
      .sw-tool-head{display:flex;align-items:center;gap:8px;margin-bottom:2px}
      .sw-tool-dot{width:7px;height:7px;border-radius:2px;background:var(--dot-color,#f05a14);flex:none}
      .sw-tool h3{margin:0;color:var(--sw-ink);font-size:13.5px;font-weight:650;line-height:1.5}
      .sw-tool-hint{margin:0 0 12px 15px;color:var(--sw-ink-3);font-size:11px;line-height:1.5}
      .sw-tool-items{display:flex;flex-wrap:wrap;gap:6px}

      .sw-foot{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:8px 18px;margin-top:34px;padding-top:18px;border-top:1px solid var(--sw-line-soft);color:var(--sw-ink-3);font-size:11.5px;line-height:1.6}
      .sw-foot strong{color:var(--sw-ink-2);font-weight:600}

      .sw-modal-backdrop{position:fixed;inset:0;z-index:9999;display:flex;align-items:center;justify-content:center;padding:24px;background:rgba(4,9,18,.76);-webkit-backdrop-filter:blur(14px);backdrop-filter:blur(14px);animation:sw-fade .18s ease-out}
      .sw-modal{width:min(1080px,100%);max-height:min(93vh,940px);overflow:auto;padding:22px;border-radius:22px;border:1px solid var(--sw-line);background:var(--sw-card);color:var(--sw-ink);box-shadow:0 34px 96px rgba(0,0,0,.52);animation:sw-rise .24s cubic-bezier(.2,.8,.2,1);font-family:"Segoe UI Variable Text","Segoe UI","PingFang SC","Microsoft YaHei UI","Microsoft YaHei",system-ui,sans-serif;font-size:14px}
      .sw-modal-head{display:flex;align-items:flex-start;justify-content:space-between;gap:16px;margin-bottom:16px}
      .sw-modal-title{display:flex;align-items:center;gap:12px;min-width:0}
      .sw-modal-title h2{margin:0;color:var(--sw-ink);font-size:19px;font-weight:700;letter-spacing:-.02em;line-height:1.4}
      .sw-modal-title p{margin:3px 0 0;color:var(--sw-ink-2);font-size:12.5px;line-height:1.6}
      .sw-modal-close{appearance:none;flex:none;display:grid;place-items:center;width:36px;height:36px;border-radius:10px;border:1px solid var(--sw-line);background:var(--sw-card);color:var(--sw-ink-2);cursor:pointer;transition:background .16s ease,color .16s ease}
      .sw-modal-close:hover{background:var(--sw-hover);color:var(--sw-ink)}
      .sw-modal-figure{margin:0;padding:14px;display:flex;justify-content:center;overflow:auto;border-radius:14px;border:1px solid var(--sw-line);background:#eef1f5}
      body[data-ds-dark-theme] .sw-modal-figure{background:#0f131a}
      .sw-modal-figure img{display:block;width:auto;max-width:100%;max-height:64vh;border-radius:5px;background:#fff;box-shadow:0 12px 30px rgba(15,28,45,.17)}
      .sw-modal-foot{display:flex;flex-wrap:wrap;align-items:center;justify-content:space-between;gap:14px;margin-top:16px}
      .sw-modal-note{margin:0;max-width:560px;color:var(--sw-ink-2);font-size:12.5px;line-height:1.75}
      .sw-modal-actions{display:flex;flex-wrap:wrap;gap:8px}
      .sw-toast{position:fixed;z-index:10002;left:50%;bottom:28px;transform:translateX(-50%);display:flex;align-items:center;gap:8px;padding:10px 16px;border-radius:999px;border:1px solid rgba(255,255,255,.15);background:#101c2c;color:#edf4fe;box-shadow:0 15px 36px rgba(0,0,0,.38);font-family:"Segoe UI","Microsoft YaHei UI",system-ui,sans-serif;font-size:12.5px;line-height:1.4;pointer-events:none;animation:sw-toast-in .22s ease-out;white-space:nowrap}
      .sw-toast svg{color:#5ee08a}
      .sw-sr-only{position:absolute!important;width:1px!important;height:1px!important;padding:0!important;margin:-1px!important;overflow:hidden!important;clip:rect(0,0,0,0)!important;white-space:nowrap!important;border:0!important}

      @keyframes sw-pulse{0%,100%{box-shadow:0 0 0 3px rgba(34,197,94,.16)}50%{box-shadow:0 0 0 5px rgba(34,197,94,.045)}}
      @keyframes sw-float{0%,100%{transform:translateY(0)}50%{transform:translateY(-6px)}}
      @keyframes sw-fade{from{opacity:0}to{opacity:1}}
      @keyframes sw-rise{from{opacity:0;transform:translateY(14px) scale(.985)}to{opacity:1;transform:translateY(0) scale(1)}}
      @keyframes sw-toast-in{from{opacity:0;transform:translate(-50%,10px)}to{opacity:1;transform:translate(-50%,0)}}
      @media (max-width:720px){
        .sw-hero{padding:24px 20px;border-radius:20px}
        .sw-proof li{padding:0 14px}
        .sw-float-a{right:-1px}
      }
      @media (prefers-reduced-motion:reduce){
        .sw-page *,.sw-modal *,.sw-toast{animation:none!important;transition:none!important}
      }
    `;

    /* ------------------------------------------------------------ components */

    function ExampleDialog({ onClose }) {
      const closeRef = useRef(null);
      useEffect(() => {
        const previous = document.activeElement;
        try { closeRef.current?.focus(); } catch { /* noop */ }
        const onKey = (event) => {
          if (event.key === 'Escape') onClose();
        };
        window.addEventListener('keydown', onKey);
        return () => {
          window.removeEventListener('keydown', onKey);
          try { previous?.focus?.(); } catch { /* noop */ }
        };
      }, [onClose]);

      return h('div', {
        className: 'sw-modal-backdrop',
        role: 'presentation',
        onMouseDown: (event) => {
          if (event.target === event.currentTarget) onClose();
        },
      },
      h('section', {
        className: 'sw-modal',
        role: 'dialog',
        'aria-modal': 'true',
        'aria-labelledby': 'sw-example-title',
      },
      h('header', { className: 'sw-modal-head' },
        h('div', { className: 'sw-modal-title' },
          h(SolidWorksMark, { size: 34 }),
          h('div', null,
            h('h2', { id: 'sw-example-title' }, '示例工程图 · 四孔安装板'),
            h('p', null, '由本插件驱动本机 SOLIDWORKS 2025 实际生成'))),
        h('button', {
          ref: closeRef,
          type: 'button',
          className: 'sw-modal-close',
          'aria-label': '关闭示例图纸',
          title: '关闭（Esc）',
          onClick: onClose,
        }, h(Glyph, { name: 'close', size: 18 }))),
      h('figure', { className: 'sw-modal-figure' },
        h('img', {
          src: EXAMPLE_IMAGE,
          alt: '四孔安装板的 SOLIDWORKS 工程图：包含主视、俯视、右视和等轴测视图，使用 A4 横向 GB 图框。',
          draggable: false,
        })),
      h('footer', { className: 'sw-modal-foot' },
        h('p', { className: 'sw-modal-note' },
          '图纸包含主视、俯视、右视与等轴测视图，采用 A4 横向 GB 图框。原生 .SLDDRW 工程文件、1600 × 1100 PNG 和 PDF 均已随附在工作区。'),
        h('div', { className: 'sw-modal-actions' },
          h('a', {
            className: 'sw-btn sw-btn-primary',
            href: EXAMPLE_IMAGE,
            download: 'solidworks-example-mounting-plate.png',
          }, h(Glyph, { name: 'download', size: 16 }), '下载示例 PNG'),
          h('button', {
            type: 'button',
            className: 'sw-btn sw-btn-soft',
            onClick: () => {
              onClose();
              goToConversation();
            },
          }, '回到对话，做我的零件', h(Glyph, { name: 'arrowRight', size: 16 }))))));
    }

    function SolidWorksPage() {
      const [dialogOpen, setDialogOpen] = useState(false);
      const [copied, setCopied] = useState(null);
      const timer = useRef(null);

      useEffect(() => () => {
        if (timer.current) clearTimeout(timer.current);
      }, []);

      const closeDialog = React.useCallback(() => setDialogOpen(false), []);

      const handleCopy = async (example) => {
        const ok = await copyText(example.prompt);
        setCopied({ id: example.id, ok });
        if (timer.current) clearTimeout(timer.current);
        timer.current = setTimeout(() => setCopied(null), ok ? 2400 : 3200);
      };

      const overlay = h(React.Fragment, null,
        copied && copied.ok ? h('div', { className: 'sw-toast', role: 'status', 'aria-live': 'polite' },
          h(Glyph, { name: 'check', size: 16 }),
          '提示词已复制，回到对话粘贴即可') : null,
        dialogOpen ? h(ExampleDialog, { onClose: closeDialog }) : null);

      return h(React.Fragment, null,
        h('div', { className: 'sw-page' },
          h('style', null, CSS),
          h('span', { className: 'sw-sr-only', role: 'status', 'aria-live': 'polite' },
            copied ? (copied.ok ? '提示词已复制' : '复制失败，请手动选择提示词') : ''),
          h('div', { className: 'sw-container' },
            h('header', { className: 'sw-topbar' },
              h('div', { className: 'sw-brand' },
                h(SolidWorksMark, { size: 30 }),
                h('span', { className: 'sw-brand-name' }, 'SolidWorks'),
                h('span', { className: 'sw-brand-divider', 'aria-hidden': true }),
                h('span', { className: 'sw-brand-sub' }, '制图工作台')),
              h('div', { className: 'sw-status' },
                h('span', { className: 'sw-status-dot', 'aria-hidden': true }),
                '本地桥接已安装 · SOLIDWORKS 2025')),

            h('section', { className: 'sw-hero', 'aria-labelledby': 'sw-headline' },
              h('div', { className: 'sw-hero-copy' },
                h('div', { className: 'sw-eyebrow' },
                  h(Glyph, { name: 'spark', size: 13 }),
                  'DSH × SOLIDWORKS 2025'),
                h('h1', { id: 'sw-headline' }, '把想法，', h('span', null, '画成零件。')),
                h('p', { className: 'sw-hero-lead' },
                  '在 DeepSeek Harness 里用中文描述你的设计。零件建模、特征编辑到工程图导出，都由本机的 SOLIDWORKS 2025 真正完成，原生文件直接留在电脑里。'),
                h('div', { className: 'sw-hero-actions' },
                  h('button', {
                    type: 'button',
                    className: 'sw-btn sw-btn-primary',
                    onClick: goToConversation,
                  }, '回到对话，开始制图', h(Glyph, { name: 'arrowRight', size: 16 })),
                  h('button', {
                    type: 'button',
                    className: 'sw-btn sw-btn-ghost',
                    onClick: () => setDialogOpen(true),
                  }, h(Glyph, { name: 'image', size: 16 }), '查看示例图纸')),
                h('ul', { className: 'sw-proof', 'aria-label': '插件能力概览' },
                  h('li', null, h('strong', null, '15 个专用命令'), h('span', null, '原生建模与出图')),
                  h('li', null, h('strong', null, '本机执行'), h('span', null, 'CAD 文件无需上传')),
                  h('li', null, h('strong', null, '多格式交付'), h('span', null, 'SLDPRT · SLDDRW · PNG · PDF')))),
              h('div', { className: 'sw-art' },
                h('span', { className: 'sw-float sw-float-a' }, h(Glyph, { name: 'expand', size: 13 }), '点击查看大图'),
                h('button', {
                  type: 'button',
                  className: 'sw-sheet-button',
                  onClick: () => setDialogOpen(true),
                  'aria-label': '打开四孔安装板的示例工程图大图',
                },
                h('div', { className: 'sw-sheet' },
                  h('img', {
                    src: EXAMPLE_IMAGE,
                    alt: '本插件生成的安装板工程图预览',
                    draggable: false,
                  }),
                  h('div', { className: 'sw-sheet-caption' },
                    h('span', null, '真实示例 · 安装板工程图'),
                    h('span', null, 'A4 · GB 图框')))),
                h('span', { className: 'sw-float sw-float-b' }, h(Glyph, { name: 'check', size: 13 }), 'SLDPRT + SLDDRW + PNG/PDF'),
                h('div', { className: 'sw-art-note' },
                  h(Glyph, { name: 'image', size: 13 }),
                  '示例图纸由插件在当前电脑上实际生成'))),

            h('section', { className: 'sw-section', 'aria-labelledby': 'sw-steps-title' },
              h('div', { className: 'sw-section-head' },
                h('div', null,
                  h('span', { className: 'sw-kicker' }, 'How it works'),
                  h('h2', { id: 'sw-steps-title' }, '三步，从想法到图纸')),
                h('p', { className: 'sw-section-desc' },
                  '不用切换软件，也不用记 API。和平时对话一样，把要求说清楚就行。')),
              h('div', { className: 'sw-steps' }, STEPS.map((step) => h('article', {
                key: step.no,
                className: 'sw-step',
                'data-step': step.no,
              },
              h('div', { className: 'sw-step-icon' }, h(Glyph, { name: step.icon, size: 21 })),
              h('h3', null, step.title),
              h('p', null, step.text),
              h('div', { className: 'sw-chip-row' },
                step.tags.map((tag) => h('span', { key: tag, className: 'sw-mini' }, tag))))))),

            h('section', { className: 'sw-section', 'aria-labelledby': 'sw-examples-title' },
              h('div', { className: 'sw-section-head' },
                h('div', null,
                  h('span', { className: 'sw-kicker' }, 'Prompt recipes'),
                  h('h2', { id: 'sw-examples-title' }, '复制一段提示词，立刻开工')),
                h('p', { className: 'sw-section-desc' },
                  '下面是可以直接发给 DSH 的示例。尺寸和特征都可以按你的想法自由修改。')),
              h('div', { className: 'sw-examples' }, EXAMPLES.map((example) => {
                const doneState = copied && copied.id === example.id ? (copied.ok ? 'true' : 'failed') : undefined;
                return h('article', { key: example.id, className: `sw-example sw-tone-${example.tone}` },
                  h('div', { className: 'sw-example-head' },
                    h('span', { className: 'sw-example-no' }, example.no),
                    h('span', { className: 'sw-tag' }, example.tag)),
                  h('h3', null, example.title),
                  h('p', null, example.desc),
                  h('div', { className: 'sw-prompt' }, example.prompt),
                  h('div', { className: 'sw-example-foot' },
                    h('span', { className: 'sw-meta' },
                      h('span', { className: 'sw-meta-dot', 'aria-hidden': true }),
                      example.meta),
                    h('button', {
                      type: 'button',
                      className: 'sw-copy',
                      'data-done': doneState,
                      onClick: () => handleCopy(example),
                      'aria-label': `复制“${example.title}”的提示词`,
                    },
                    h(Glyph, { name: doneState === 'true' ? 'check' : 'copy', size: 14 }),
                    doneState === 'true' ? '已复制' : doneState === 'failed' ? '请手动复制' : '复制提示词')));
              })),

            h('section', { className: 'sw-section', 'aria-labelledby': 'sw-toolkit-title' },
              h('div', { className: 'sw-section-head' },
                h('div', null,
                  h('span', { className: 'sw-kicker' }, 'Toolbox'),
                  h('h2', { id: 'sw-toolkit-title' }, '从草图到图纸，一站完成')),
                h('p', { className: 'sw-section-desc' },
                  '15 个专用命令覆盖零件建模、修改、检查与出图，全部通过本机 SOLIDWORKS 2025 执行。')),
              h('div', { className: 'sw-tools' }, TOOLKIT.map((group) => h('article', { key: group.title, className: 'sw-tool' },
                h('div', { className: 'sw-tool-head' },
                  h('span', { className: 'sw-tool-dot', style: { '--dot-color': group.color } }),
                  h('h3', null, group.title)),
                h('p', { className: 'sw-tool-hint' }, group.hint),
                h('div', { className: 'sw-tool-items' },
                  group.items.map((item) => h('span', { key: item, className: 'sw-mini' }, item))))))),

            h('footer', { className: 'sw-foot' },
              h('span', null, h('strong', null, 'SolidWorks 制图工作台'), ' · 由 DeepSeek Harness 与 dsh-plugin-solidworks 驱动'),
              h('span', null, `本地运行 · v${VERSION}`)))),
        overlay ? (typeof createPortal === 'function' && document.body
          ? createPortal(overlay, document.body)
          : overlay) : null));
    }

    /* ------------------------------------------------------------- lifecycle */

    function apply(ctx) {
      ctx.inject(['layout'], (scope) => {
        layoutService = scope.layout;
        scope.effect(() => () => {
          if (layoutService === scope.layout) layoutService = undefined;
        });
      });

      const disposers = [
        ctx.slots.inject('main', () => ctx.slots.register({
          name: 'main',
          key: PANEL_ID,
        }, SolidWorksPage)),
        ctx.slots.inject('sidebar.panellist', () => ctx.slots.register({
          name: 'sidebar.panellist',
          id: PANEL_ID,
          order: 2,
          label: () => 'SolidWorks',
        }, ({ size = 18 } = {}) => h(SolidWorksMark, { size }))),
      ];

      ctx.effect(() => () => {
        for (const dispose of disposers) {
          if (typeof dispose === 'function') {
            try { dispose(); } catch { /* the slot may already be gone during teardown */ }
          }
        }
      });
    }

    return {
      name: NS,
      inject: ['slots'],
      apply,
    };
  },
});
