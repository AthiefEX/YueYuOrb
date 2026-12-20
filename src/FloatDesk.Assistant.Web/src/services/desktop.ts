import type { CreateMessageRequest, MessageStreamEvent } from './api/types.js'
import { create } from 'zustand'

type Host = {
  postMessage(value: unknown): void
  addEventListener(type: 'message', listener: (event: MessageEvent) => void): void
  addEventListener(type: 'sharedbufferreceived', listener: (event: SharedBufferEvent) => void): void
  removeEventListener(type: 'message', listener: (event: MessageEvent) => void): void
  releaseBuffer(buffer: ArrayBuffer): void
}
type SharedBufferEvent = {
  getBuffer(): ArrayBuffer
  additionalData?: { kind?: string; batch?: string; index?: number; count?: number; name?: string }
}
type DroppedFile = { batch: string; index: number; count: number; file: File }
const droppedFileListeners = new Set<(entry: DroppedFile) => void>()

export const desktop = (window as Window & { chrome?: { webview?: Host } }).chrome?.webview
export const onDesktopDroppedFile = (listener: (entry: DroppedFile) => void) => {
  droppedFileListeners.add(listener)
  return () => { droppedFileListeners.delete(listener) }
}

desktop?.addEventListener('sharedbufferreceived', (event) => {
  const buffer = event.getBuffer()
  try {
    const meta = event.additionalData
    if (meta?.kind !== 'drop-file' || typeof meta.batch !== 'string' || typeof meta.name !== 'string' ||
        typeof meta.count !== 'number' || !Number.isInteger(meta.count) || meta.count < 1 || meta.count > 12 ||
        typeof meta.index !== 'number' || !Number.isInteger(meta.index) || meta.index < 0 || meta.index >= meta.count ||
        buffer.byteLength < 1 || buffer.byteLength > 64 * 1024 * 1024 || droppedFileListeners.size === 0) return
    const file = new File([buffer], meta.name)
    for (const receive of droppedFileListeners) receive({ batch: meta.batch, index: meta.index, count: meta.count, file })
  } finally { desktop?.releaseBuffer(buffer) }
})
export const openDesktopSettings = () => desktop?.postMessage({ action: 'settings' })
export const deleteDesktopSession = (sessionId: string) =>
  desktop?.postMessage({ action: 'delete', sessionId })

export class DesktopAttachmentExpiredError extends Error {}

type Choice = { id: string; name: string }
type DesktopState = {
  uiStyle: 'cloudmoon' | 'endfield'; title: string; sendMode: number; shortcut: string; skills: Choice[]; selectedSkills: string[];
  status: string; autoSend: boolean; nativeFiles: boolean; enabled: boolean; voiceEnabled: boolean; connectionReady: boolean
}
export const useDesktop = create<DesktopState>(() => ({
  uiStyle: 'cloudmoon', title: '', sendMode: 0, shortcut: '', skills: [], selectedSkills: [], status: '', autoSend: false, nativeFiles: false,
  enabled: false, voiceEnabled: false, connectionReady: false,
}))
desktop?.addEventListener('message', ({ data }) => {
  if (data.kind === 'preferences') {
    const uiStyle = data.uiStyle === 'endfield' ? 'endfield' : 'cloudmoon'
    document.body.setAttribute('data-ui-style', uiStyle)
    useDesktop.setState({ uiStyle, title: data.title, sendMode: data.sendMode, shortcut: data.shortcut, autoSend: data.autoSend,
      nativeFiles: data.nativeFiles === true, enabled: data.enabled === true, voiceEnabled: data.voiceEnabled === true,
      connectionReady: data.connectionReady === true })
    document.title = data.title
    document.documentElement.toggleAttribute('data-desktop-background', Boolean(data.useImage))
  }
  if (data.kind === 'options') useDesktop.setState({ skills: data.skills })
  if (data.kind === 'status') useDesktop.setState({ status: data.status })
})

export const shouldDesktopSend = (event: KeyboardEvent) => {
  if (event.isComposing || event.repeat) return false
  const { sendMode, shortcut } = useDesktop.getState()
  if (sendMode === 0) return event.key === 'Enter' && event.ctrlKey && !event.altKey && !event.metaKey && !event.shiftKey
  if (sendMode === 1) return event.key === 'Enter' && !event.ctrlKey && !event.altKey && !event.metaKey && !event.shiftKey
  const parts = shortcut.toLowerCase().split('+').map((part) => part.trim())
  const key = parts.pop()
  return (key === event.key.toLowerCase() || key === 'return' && event.key === 'Enter') &&
    event.ctrlKey === (parts.includes('ctrl') || parts.includes('control')) &&
    event.shiftKey === parts.includes('shift') && event.altKey === parts.includes('alt') &&
    event.metaKey === (parts.includes('win') || parts.includes('windows'))
}

export async function* streamDesktop(
  sessionId: string, body: CreateMessageRequest, signal: AbortSignal
): AsyncGenerator<MessageStreamEvent> {
  const host = desktop
  if (!host) throw new Error('月语宿主不可用。')
  signal.throwIfAborted()
  const id = crypto.randomUUID()
  let detach = () => {}
  let finished = false
  const stream = new ReadableStream<{ kind: string; text: string }>({
    start(controller) {
      const receive = ({ data }: MessageEvent) => {
        if (data?.id !== id) return
        if (data.kind === 'text' || data.kind === 'thinking') controller.enqueue({ kind: data.kind, text: String(data.text) })
        if (data.kind === 'error' || data.kind === 'done') {
          finished = true
          cleanup()
          if (data.kind === 'error') controller.enqueue({
            kind: data.code === 'attachment-expired' ? 'attachment-expired' : 'error', text: String(data.text),
          })
          controller.close()
        }
      }
      const abort = () => {
        finished = true
        cleanup()
        host.postMessage({ action: 'cancel', id })
        controller.error(signal.reason)
      }
      const cleanup = () => {
        host.removeEventListener('message', receive)
        signal.removeEventListener('abort', abort)
      }
      detach = cleanup
      host.addEventListener('message', receive)
      signal.addEventListener('abort', abort, { once: true })
      const state = useDesktop.getState()
      try {
        host.postMessage({ action: 'chat', id, sessionId, messages: body.messages,
          skills: state.selectedSkills, thinking: body.thinking.type === 'enabled',
          search: body.tools.some((tool) => tool.type === 'deepseek_web_search') })
      } catch (error) {
        finished = true
        cleanup()
        throw error
      }
      useDesktop.setState({ selectedSkills: [] })
    },
  })
  const reader = stream.getReader()
  try {
    let active: 'thinking' | 'text' | undefined
    let index = -1
    for (;;) {
      const item = await reader.read()
      if (item.done) break
      if (item.value.kind === 'error' || item.value.kind === 'attachment-expired') {
        if (active) yield { type: 'content_block_stop', index }
        if (item.value.kind === 'attachment-expired') throw new DesktopAttachmentExpiredError(item.value.text)
        throw new Error(item.value.text)
      }
      const kind = item.value.kind === 'thinking' ? 'thinking' : 'text'
      if (kind !== active) {
        if (active) yield { type: 'content_block_stop', index }
        active = kind
        index++
        yield { type: 'content_block_start', index, content_block: kind === 'thinking' ? { type: 'thinking', thinking: '', signature: '' } : { type: 'text', text: '' } }
      }
      yield { type: 'content_block_delta', index, delta: kind === 'thinking' ?
        { type: 'thinking_delta', thinking: item.value.text } : { type: 'text_delta', text: item.value.text } }
    }
    if (active) yield { type: 'content_block_stop', index }
    const question = body.messages.findLast((message) => message.role === 'user')
    const title = typeof question?.content === 'string' ? question.content :
      question?.content.find((block) => block.type === 'text')?.text
    yield { type: 'message_delta', delta: { stop_reason: 'end_turn', stop_sequence: null, title: title?.trim().slice(0, 38) } }
    yield { type: 'message_stop' }
  } finally {
    detach()
    if (!finished) host.postMessage({ action: 'cancel', id })
    reader.releaseLock()
  }
}
