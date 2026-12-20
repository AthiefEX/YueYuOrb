import clsx from 'clsx'
import { useEffect, useId, useLayoutEffect, useMemo, useRef, useState } from 'react'
import { useTranslate } from '../../i18n/index.js'
import { IconCheckOutline16, IconChevronDownOutline14, IconPanelLeftOutline16, IconSettingsOutline16, NewChatIcon } from '../base/icons.js'
import { setSiderCollapsed } from '../../services/settings.js'
import { groupSessions } from '../../services/chat/sessionGroups.js'
import { newChat, removeSession, useChatStore } from '../../services/chat/store.js'
import type { SessionSummary } from '../../services/chat/types.js'
import { Button } from '../base/Button.js'
import { IconButton } from '../base/IconButton.js'
import { Modal } from '../base/Modal.js'
import { useDismiss } from '../base/anchored.js'
import { showToast } from '../base/toastState.js'
import { openSettings } from '../settings/settingsDialogState.js'
import { desktop, openDesktopSettings, useDesktop } from '../../services/desktop.js'
import { closeMobileSider, useMobileSider } from './mobileSiderState.js'
import { SessionItem } from './SessionItem.js'
import styles from './Sider.module.css'

/** 展开的侧边栏：名称与收起按钮、开启新对话、按时间分组的会话列表、底部设置；移动端放在抽屉里，收起按钮关闭抽屉 */
export const Sider = ({ mobile = false }: { mobile?: boolean }) => {
  const t = useTranslate()
  const sessions = useChatStore((state) => state.sessions)
  const activeId = useChatStore((state) => state.activeId)
  const [now, setNow] = useState(Date.now)
  const groups = useMemo(() => groupSessions(sessions, now, t), [sessions, now, t])
  const endfield = useDesktop((state) => state.uiStyle === 'endfield')
  const [filter, setFilter] = useState('')
  const currentFilter = endfield && groups.some((group) => group.key === filter) ? filter : ''
  const visibleGroups = currentFilter ? groups.filter((group) => group.key === currentFilter) : groups
  const [deleting, setDeleting] = useState<SessionSummary | null>(null)
  const [deletePending, setDeletePending] = useState(false)

  useEffect(() => {
    let timer: ReturnType<typeof setTimeout>
    const refresh = () => {
      clearTimeout(timer)
      const time = Date.now()
      setNow(time)
      const midnight = new Date(time).setHours(24, 0, 0, 0)
      timer = setTimeout(refresh, midnight - time)
    }
    const onVisibilityChange = () => {
      if (document.visibilityState === 'visible') {
        refresh()
      }
    }
    refresh()
    document.addEventListener('visibilitychange', onVisibilityChange)
    window.addEventListener('focus', refresh)
    return () => {
      clearTimeout(timer)
      document.removeEventListener('visibilitychange', onVisibilityChange)
      window.removeEventListener('focus', refresh)
    }
  }, [])

  const collapse = (
    <IconButton
      size="m"
      icon={<IconPanelLeftOutline16 />}
      tooltip={t('collapseSiderbarButton')}
      tooltipPlacement="bottom"
      onClick={() => (mobile ? closeMobileSider() : setSiderCollapsed(true))}
    />
  )
  const create = (
    <button
      type="button"
      className={styles.newChat}
      onClick={() => {
        newChat()
        setFilter('')
        closeMobileSider()
      }}
    >
      <span className={styles.newChatIcon}>
        <NewChatIcon />
      </span>
      {t('newChat')}
    </button>
  )
  return (
    <div className={clsx(styles.sider, mobile && styles.mobile, desktop && styles.desktop)}>
      {desktop ? (
        <div className={styles.desktopTop}>{create}{collapse}</div>
      ) : (
        <>
          <div className={styles.top}><WorkspaceTitle />{collapse}</div>
          {create}
        </>
      )}
      <div className={styles.listWrap}>
        <div className={styles.list}>
          {visibleGroups.map((group) => (
            <div key={group.key} className={styles.section}>
              <div className={styles.sectionHeader}>{group.label}</div>
              {group.sessions.map((session) => (
                <SessionItem
                  key={session.id}
                  session={session}
                  active={session.id === activeId}
                  onDelete={() => setDeleting(session)}
                />
              ))}
            </div>
          ))}
        </div>
      </div>
      {endfield && (
        <SessionFilter
          label={t('sessionFilterLabel')}
          options={[{ key: '', label: t('allSessions') }, ...groups]}
          value={currentFilter}
          onChange={setFilter}
        />
      )}
      <div className={styles.bottom}>
        <button type="button" className={styles.settings} onClick={() => desktop ? openDesktopSettings() : openSettings('general')}>
          <span className={styles.settingsIcon}>
            <IconSettingsOutline16 />
          </span>
          <span className={styles.settingsLabel}>{t('settings')}</span>
        </button>
      </div>
      {deleting ? (
        <Modal
          title={t('deleteSessionModalContentTitle')}
          onClose={() => {
            if (!deletePending) {
              setDeleting(null)
            }
          }}
          footer={
            <>
              <Button variant="outlined" disabled={deletePending} onClick={() => setDeleting(null)}>
                {t('cancel')}
              </Button>
              <Button
                variant="danger"
                disabled={deletePending}
                onClick={async () => {
                  setDeletePending(true)
                  try {
                    if (await removeSession(deleting.id)) {
                      setDeleting(null)
                    } else {
                      showToast({ key: 'sessionDeleteFailed', type: 'error' })
                    }
                  } finally {
                    setDeletePending(false)
                  }
                }}
              >
                {t('delete')}
              </Button>
            </>
          }
        >
          {t('deleteSessionWithFilesDescription')}
        </Modal>
      ) : null}
    </div>
  )
}

function SessionFilter({ label, options, value, onChange }: {
  label: string
  options: { key: string; label: string }[]
  value: string
  onChange: (value: string) => void
}) {
  const [open, setOpen] = useState(false)
  const menuId = useId()
  const root = useRef<HTMLDivElement>(null)
  const trigger = useRef<HTMLButtonElement>(null)
  const menu = useRef<HTMLDivElement>(null)

  useDismiss(open, [root], () => {
    if (menu.current?.contains(document.activeElement)) {
      trigger.current?.focus()
    }
    setOpen(false)
  }, { captureEscape: true })

  useLayoutEffect(() => {
    if (open) {
      menu.current?.querySelector<HTMLButtonElement>('[aria-checked="true"]')?.focus()
    }
  }, [open])

  return (
    <div ref={root} className={styles.sessionFilterRoot} onBlur={(event) => {
      if (!event.currentTarget.contains(event.relatedTarget)) setOpen(false)
    }}>
      <button
        ref={trigger}
        type="button"
        className={styles.sessionFilter}
        aria-label={label}
        aria-describedby={`${menuId}-selection`}
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        onClick={() => setOpen((previous) => !previous)}
        onKeyDown={(event) => {
          if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
            event.preventDefault()
            setOpen(true)
          }
        }}
      >
        <span id={`${menuId}-selection`}>{options.find((option) => option.key === value)?.label}</span>
        <IconChevronDownOutline14 />
      </button>
      {open && (
        <div
          ref={menu}
          id={menuId}
          className={styles.sessionFilterMenu}
          role="menu"
          aria-label={label}
          onKeyDown={(event) => {
            const items = Array.from(event.currentTarget.querySelectorAll<HTMLButtonElement>('button'))
            const index = items.indexOf(document.activeElement as HTMLButtonElement)
            const last = items.length - 1
            let next: number
            switch (event.key) {
              case 'ArrowDown': next = (index + 1) % items.length; break
              case 'ArrowUp': next = index > 0 ? index - 1 : last; break
              case 'Home': next = 0; break
              case 'End': next = last; break
              default: return
            }
            event.preventDefault()
            items[next]?.focus()
          }}
        >
          {options.map((option) => (
            <button
              key={option.key}
              type="button"
              role="menuitemradio"
              aria-checked={option.key === value}
              tabIndex={-1}
              className={styles.sessionFilterOption}
              onClick={() => {
                onChange(option.key)
                trigger.current?.focus()
                setOpen(false)
              }}
            >
              <span>{option.label}</span>
              {option.key === value && <IconCheckOutline16 />}
            </button>
          ))}
        </div>
      )}
    </div>
  )
}

/** 移动端抽屉：浮在页面上方，点空白区域关闭。 */
export const MobileSider = () => {
  const open = useMobileSider((state) => state.open)
  if (!open) {
    return null
  }
  return (
    <>
      <div className={styles.drawerMask} onClick={closeMobileSider} />
      <div className={styles.drawer}>
        <Sider mobile />
      </div>
    </>
  )
}
function WorkspaceTitle() {
  const t = useTranslate()
  const title = useDesktop((state) => state.title)
  return <div className={styles.appName}>{title || t('appName')}</div>
}
