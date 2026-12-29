import { spawn } from 'node:child_process'
import { existsSync } from 'node:fs'
import { fileURLToPath } from 'node:url'

/** Cordis plugin name used in loader diagnostics. */
export const name = 'solidworks'

/** The plugin needs the host tool registry and the current Session's workspace directory. */
export const inject = ['tools', 'workingDirectory']

const DEFAULT_BRIDGE_PATH = fileURLToPath(new URL('../bridge/DshSolidWorksBridge.exe', import.meta.url))
const CALL_TIMEOUT_MS = 180000
const MAX_OUTPUT_CHARS = 16 * 1024 * 1024

const COMMANDS = [
  'ping',
  'list_documents',
  'inspect_document',
  'new_part',
  'add_boss',
  'add_cut',
  'revolve',
  'add_fillet',
  'add_chamfer',
  'shell',
  'save_part',
  'make_drawing',
  'set_view',
  'model_view_names',
  'close_document',
]

const DESCRIPTION = `直接控制这台 Windows 电脑上的 SOLIDWORKS 2025（原生 COM API）：读取文档、创建/修改三维零件、保存 SLDPRT、生成原生工程图 SLDDRW，并导出 PNG/PDF。

每次调用选择一个 command，并把该命令的参数放进 args 对象。长度默认单位 mm，可用 args.units 指定 mm/cm/m/in。相对输出路径相对于当前 DSH 会话的工作区目录解析；也可以传入 Windows 绝对路径。多数命令通过 args.target 选择已有文档（标题或完整路径）；省略时使用当前活动文档。

典型工作流：
1. ping 查看 SOLIDWORKS 版本、活动文档与文档列表；若 SOLIDWORKS 尚未启动可先调用 ping，args={"launch":true}。
2. new_part 新建空白零件。
3. 用 add_boss 建立基体，再用 add_cut / add_fillet / add_chamfer / shell / revolve 逐步加工；每一步都会重建模型并返回 JSON。
4. save_part 把零件保存到本机绝对路径（或工作区相对路径）。
5. make_drawing 从已保存的零件生成工程图并保存 SLDDRW；默认导出 PNG，可选 PDF。PNG 的完整路径在 result.exports.png_path，可用 read_image 查看并检查视图是否正确。

命令与 args：
• ping — 检查连接。可选 launch:boolean（默认 true，仅 ping 会自动启动 SOLIDWORKS）。
• list_documents — 列出当前 SOLIDWORKS 进程中的文档及活动文档。
• inspect_document — 检查活动/目标文档：零件的特征、实体数、包围盒尺寸，或工程图的视图列表。
• new_part — 新建零件模板；可选 template（.prtdot 路径），reuse_active:true 重用当前零件。
• add_boss — 拉伸凸台。必填 depth；shape 默认 rectangle，支持 rectangle(width,height)、square(side)、circle/hole(diameter 或 radius)、slot/obround(length,width)、polygon(sides,radius 或 across_flats/across_corners)。可选 plane（默认 "Front"，也可 "Top"/"Right" 或 {"ref":"Front","offset":20}）、cx/cy（轮廓在草图平面的中心偏移）、reverse、base、start_offset、name。
• add_cut — 拉伸切除。参数同 add_boss 的轮廓与平面；cut_type 为 blind（默认，需 depth）、through 或 through_both；reverse 可强制方向，省略时会自动尝试切入实体的方向。
• revolve — 旋转凸台/切除轮廓。shape 同上，angle/angle_deg 默认 360°，axis 默认垂直中心线；可设置 axis={"ref":"local","dir":"vertical","at":15} 将旋转轴水平偏移，或 {"ref":"local","dir":"horizontal"}。轮廓必须封闭且不穿过旋转轴。可选 plane、reverse、base。
• add_fillet — 圆角。必填 radius；edges 为 1 起始的边索引数组（默认 [1]），或 "all"。边按实体边列表顺序编号，不确定时先 inspect_document 再用小范围测试。
• add_chamfer — 倒角。必填 distance；chamfer_type 默认 equal，可选 angle/distance_angle（配合 angle，默认 45°）或 two_distances/distance_distance（配合 other_distance）；edges 同 add_fillet。
• shell — 抽壳为等壁厚空心体。必填 thickness；可选 outward=true、name。
• save_part — 保存零件。若未传入 path 则保存回当前路径；未保存的新零件必须给 path（例如 "output/bracket.sldprt"，相对当前会话工作区），自动补 .sldprt 扩展名。
• make_drawing — 从已保存的零件创建原生工程图。源零件须先 save_part；可选 target 指定该零件。可选 paper=A0..A4（或 A4P 竖版）、orientation=landscape|portrait、template（.drwdot）、views（默认 ["front","top","right","iso"]，可用 back/bottom/left/trimetric/dimetric，最多 6 个）、include_dimensions:true、drawing_path/output、export_png（默认 true）、export_pdf（默认 false）、png_path、pdf_path、png_width（默认 1600）、png_height（默认 1100）。返回 result.drawing_path、result.exports.png_path / pdf_path、views 与 warnings。
• set_view — 将文档视图调整为 front/back/top/bottom/left/right/iso（零件视图或工程图图纸视图）。
• model_view_names — 列出文档可用的模型视图名。
• close_document — 关闭活动或 target 指定的文档。注意：未保存的修改可能触发 SOLIDWORKS 保存提示。

示例（单次调用）：
{"command":"new_part","args":{}}
{"command":"add_boss","args":{"shape":"rectangle","width":100,"height":60,"depth":20}}
{"command":"add_cut","args":{"shape":"circle","diameter":12,"cx":25,"cy":0,"cut_type":"through","depth":20}}
{"command":"add_fillet","args":{"radius":3,"edges":[2,3]}}
{"command":"save_part","args":{"path":"output/bracket.sldprt"}}
{"command":"make_drawing","args":{"paper":"A4","views":["front","top","right","iso"],"export_png":true,"export_pdf":true}}

注意：建模失败时 SOLIDWORKS 可能保留一个未闭合草图；下一次建模命令会自动关闭它。该插件直接操作 SOLIDWORKS 界面中的同一文档，所有调用串行执行，不并发。`;

const PARAMETERS = {
  type: 'object',
  properties: {
    command: {
      type: 'string',
      enum: COMMANDS,
      description: '要执行的 SOLIDWORKS 桥接命令。',
    },
    args: {
      type: 'object',
      additionalProperties: true,
      description: '该命令的参数对象；省略等同空对象。字段说明见工具描述。',
    },
  },
  required: ['command'],
  additionalProperties: false,
}

const OUTPUT_SCHEMA = {
  type: 'object',
  properties: {
    ok: { type: 'boolean' },
    command: { type: 'string' },
    bridge_version: { type: 'string' },
    result: {
      type: 'object',
      additionalProperties: true,
      description: 'SOLIDWORKS 桥接程序返回的命令结果。',
    },
  },
  required: ['ok', 'command', 'bridge_version', 'result'],
  additionalProperties: false,
}

function isRecord(value) {
  return value !== null && typeof value === 'object' && !Array.isArray(value)
}

function parseToolInput(input) {
  if (!isRecord(input)) throw new Error('solidworks: arguments must be an object with "command" and optional "args".')
  const { command } = input
  if (typeof command !== 'string' || !COMMANDS.includes(command)) {
    throw new Error(`solidworks: unknown command "${String(command)}". Supported commands: ${COMMANDS.join(', ')}.`)
  }
  const payload = input.args === undefined ? {} : input.args
  if (!isRecord(payload)) throw new Error('solidworks: "args" must be a JSON object.')
  if (Object.hasOwn(payload, 'command')) throw new Error('solidworks: "args" must not contain a "command" key.')
  return { command, payload }
}

function clip(text, max = 3000) {
  return text.length <= max ? text : `${text.slice(0, max)}… (${text.length - max} more chars)`
}

function failureMessage(envelope, fallback) {
  const extra = Object.fromEntries(Object.entries(envelope).filter(([key]) => key !== 'ok' && key !== 'error'))
  const detail = Object.keys(extra).length > 0 ? ` ${JSON.stringify(extra)}` : ''
  return `SOLIDWORKS bridge error: ${envelope.error ?? fallback}${detail}`
}

/**
 * Run one bridge request. The bridge is a short-lived 64-bit .NET Framework
 * process that attaches to the running SOLIDWORKS instance through COM, reads
 * one JSON request from stdin, writes one JSON envelope to stdout, and exits.
 */
function resolveWorkspaceDirectory(ctx, exec) {
  try {
    const session = exec?.agent?.session
    if (ctx.workingDirectory && session) return ctx.workingDirectory.get(session)
  } catch {
    // Fall back to the host process directory when no Session is attached.
  }
  return process.cwd()
}

function runBridge(bridgePath, request, externalSignal, cwd) {
  return new Promise((resolve, reject) => {
    if (!existsSync(bridgePath)) {
      reject(new Error(`solidworks: bridge executable not found at "${bridgePath}". Reinstall the plugin bundle so its bundled bridge files are present.`))
      return
    }
    if (externalSignal?.aborted) {
      reject(externalSignal.reason instanceof Error ? externalSignal.reason : new Error('SOLIDWORKS operation was cancelled.'))
      return
    }

    let child
    try {
      child = spawn(bridgePath, [], {
        stdio: ['pipe', 'pipe', 'pipe'],
        windowsHide: true,
        // Resolve the bridge's relative output paths from the Session workspace,
        // not from the host process's (usually profile) directory.
        cwd,
      })
    } catch (error) {
      reject(new Error(`solidworks: could not start bridge "${bridgePath}": ${error.message}`))
      return
    }

    let stdout = ''
    let stderr = ''
    let aborted = false
    let timedOut = false
    let settled = false
    let timer

    const finish = (error, value) => {
      if (settled) return
      settled = true
      clearTimeout(timer)
      externalSignal?.removeEventListener('abort', onAbort)
      if (error) reject(error)
      else resolve(value)
    }

    const terminate = () => {
      try { child.kill() } catch { /* already exited */ }
    }

    const onAbort = () => {
      aborted = true
      terminate()
    }

    timer = setTimeout(() => {
      timedOut = true
      terminate()
    }, CALL_TIMEOUT_MS)
    externalSignal?.addEventListener('abort', onAbort, { once: true })

    child.stdout.setEncoding('utf8')
    child.stderr.setEncoding('utf8')
    child.stdout.on('data', chunk => {
      stdout += chunk
      if (stdout.length > MAX_OUTPUT_CHARS) {
        terminate()
        finish(new Error('solidworks: bridge returned more than 16 MB of output; the operation was terminated.'))
      }
    })
    child.stderr.on('data', chunk => {
      stderr += chunk
      if (stderr.length > MAX_OUTPUT_CHARS) stderr = stderr.slice(0, MAX_OUTPUT_CHARS)
    })
    child.on('error', error => {
      finish(new Error(`solidworks: could not run bridge "${bridgePath}": ${error.message}`))
    })
    child.on('close', (code, exitSignal) => {
      if (settled) return
      if (aborted) {
        finish(externalSignal?.reason instanceof Error ? externalSignal.reason : new Error('SOLIDWORKS operation was cancelled.'))
        return
      }
      if (timedOut) {
        finish(new Error(`solidworks: "${request.command}" did not finish within ${Math.round(CALL_TIMEOUT_MS / 1000)} seconds. Check whether SOLIDWORKS is waiting on a dialog.`))
        return
      }

      const text = stdout.trim().replace(/^\uFEFF/, '')
      let envelope
      try {
        envelope = JSON.parse(text)
      } catch {
        const stderrText = stderr.trim() ? ` stderr: ${clip(stderr.trim())}` : ''
        finish(new Error(`solidworks: bridge exited with code ${code ?? 'unknown'}${exitSignal ? ` (${exitSignal})` : ''} without valid JSON.${stderrText} stdout: ${clip(text) || '(empty)'}`))
        return
      }

      if (!isRecord(envelope)) {
        finish(new Error('solidworks: bridge returned a non-object JSON envelope.'))
        return
      }
      if (envelope.ok !== true) {
        finish(new Error(failureMessage(envelope, `exit code ${code ?? 'unknown'}`)))
        return
      }
      if (code !== 0) {
        finish(new Error(`solidworks: bridge exited with code ${code ?? 'unknown'} after reporting success for "${request.command}".`))
        return
      }
      if (typeof envelope.command !== 'string' || typeof envelope.bridge_version !== 'string' || !isRecord(envelope.result)) {
        finish(new Error('solidworks: bridge returned an invalid success envelope (missing command, bridge_version, or result).'))
        return
      }

      finish(null, {
        ok: true,
        command: envelope.command,
        bridge_version: envelope.bridge_version,
        result: envelope.result,
      })
    })

    // The bridge can exit before reading stdin (for example a startup failure).
    // An EPIPE here is reported through the close/error path above.
    child.stdin.on('error', () => {})
    child.stdin.end(JSON.stringify({ ...request.payload, command: request.command }), 'utf8')
  })
}

function renderResult(_args, value) {
  const note = value.command === 'make_drawing' && isRecord(value.result.exports) && value.result.exports.png_path
    ? `\n\n导出的工程图 PNG：${value.result.exports.png_path}（可调用 read_image 查看检查）。`
    : ''
  return [{
    type: 'text',
    text: `SOLIDWORKS ${value.command} 已完成。\n${JSON.stringify(value.result, null, 2)}${note}`,
  }]
}

function describeCall(args) {
  if (!isRecord(args) || typeof args.command !== 'string') return undefined
  return {
    card: 'generic',
    title: `SOLIDWORKS · ${args.command}`,
    kind: 'other',
    rawInput: isRecord(args.args) && Object.keys(args.args).length > 0 ? args.args : undefined,
  }
}

/**
 * Register the `solidworks` tool with the calling DSH profile.
 * @param {object} ctx - Cordis plugin context; `tools` is injected.
 * @param {{ bridgePath?: string }} [config] - Optional local override of the bridge executable.
 */
export function apply(ctx, config = {}) {
  const bridgePath = typeof config?.bridgePath === 'string' && config.bridgePath.trim()
    ? config.bridgePath.trim()
    : DEFAULT_BRIDGE_PATH

  ctx.tools.register({
    name: 'solidworks',
    description: DESCRIPTION,
    parameters: PARAMETERS,
    output: {
      schema: OUTPUT_SCHEMA,
      render: renderResult,
    },
    timeoutMs: CALL_TIMEOUT_MS,
    isConcurrencySafe: () => false,
    presentCall: describeCall,
    async execute(input, exec) {
      const request = parseToolInput(input)
      return runBridge(bridgePath, request, exec?.signal, resolveWorkspaceDirectory(ctx, exec))
    },
  })
}
