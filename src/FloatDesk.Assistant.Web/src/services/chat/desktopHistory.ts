import { desktop } from '../desktop.js'
import { clearHistory, exportHistory, importHistory } from './backup.js'
import { loadSession, loadSessionSummaries, saveSession } from './db.js'
import { useChatStore } from './store.js'
import type { Message, Session } from './types.js'
import { showToast } from '../../components/base/toastState.js'

const migrationMarker = 'yueyu:sqlite-conversations-v1'

export const bindDesktopHistory = () => {
  if (!desktop) return
  const host = desktop
  let migration = Promise.resolve()
  let failed = false
  const receive = ({ data }: MessageEvent) => {
    if (data.kind === 'history-migrate') {
      migration = migration.then(async () => {
        const item = data.session
        if (await loadSession(item.id)) return
        const session: Session = {
          id: item.id, title: item.title, createdAt: item.createdAt, updatedAt: item.updatedAt,
          messages: item.messages.map((entry: { role: string; id: string; content: string; createdAt: number }): Message =>
            entry.role === 'user'
              ? { id: entry.id, role: 'user', createdAt: entry.createdAt, content: entry.content, files: [] }
              : { id: entry.id, role: 'assistant', createdAt: entry.createdAt,
                  model: null, status: 'done', prefix: false, blocks: [{ type: 'text', text: entry.content }] }
          ),
        }
        await saveSession(session)
      }).catch(() => { failed = true })
    }
    if (data.kind === 'history-migrated') {
      void migration.then(async () => {
        if (failed) return
        const sessions = await loadSessionSummaries()
        useChatStore.setState({ sessions: sessions.sort((a, b) => b.updatedAt - a.updatedAt) })
        localStorage.setItem(migrationMarker, '1')
      })
    }
    if (data.kind === 'history-action') {
      void (async () => {
        try {
          if (data.action === 'import') {
            const response = await fetch(data.url)
            if (!response.ok) throw new Error('历史文件读取失败')
            await importHistory(new File([await response.blob()], 'YueYu-history.zip'))
          } else if (data.action === 'export') {
            const { name, blob } = await exportHistory()
            const url = URL.createObjectURL(blob)
            const anchor = document.createElement('a')
            anchor.href = url
            anchor.download = name
            anchor.click()
            setTimeout(() => URL.revokeObjectURL(url), 60_000)
          } else if (data.action === 'clear') {
            await clearHistory()
            host.postMessage({ action: 'history-cleared', confirmation: data.confirmation })
            showToast({ key: 'historyDeleted' })
          }
        } catch {
          showToast({ key: data.action === 'clear' ? 'historyDeleteFailed' : 'historyImportFailed', type: 'error' })
        }
      })()
    }
  }
  host.addEventListener('message', receive)
  if (localStorage.getItem(migrationMarker) !== '1') host.postMessage({ action: 'migrate' })
  return () => host.removeEventListener('message', receive)
}
