import { useDesktop } from '../../services/desktop.js'
import { Tooltip } from '../base/Tooltip.js'
import { IconAtOutline16 } from '../base/icons.js'
import styles from './ChatInput.module.css'
import voiceStyles from './VoiceButton.module.css'

export const SkillButton = ({ open, toggle }: { open: boolean; toggle: () => void }) => (
  <Tooltip content="本轮调用 Skill">
    <button type="button" className={voiceStyles.button} aria-label="本轮调用 Skill" aria-expanded={open} onClick={toggle}>
      <IconAtOutline16 />
    </button>
  </Tooltip>
)

export const SkillPicker = () => {
  const skills = useDesktop((state) => state.skills)
  const selectedSkills = useDesktop((state) => state.selectedSkills)
  return (
    <div className={styles.skillPicker} role="group" aria-label="本轮调用 Skill">
      {skills.length === 0 && <span>请在助手设置中添加 Skill</span>}
      {skills.map((skill) => (
        <button
          key={skill.id}
          type="button"
          className={styles.skillChip}
          aria-pressed={selectedSkills.includes(skill.id)}
          onClick={() => useDesktop.setState(({ selectedSkills: current }) => ({
            selectedSkills: current.includes(skill.id)
              ? current.filter((id) => id !== skill.id)
              : [...current, skill.id],
          }))}
        >
          {skill.name}
        </button>
      ))}
    </div>
  )
}

export const DesktopStatus = () => {
  const status = useDesktop((state) => state.status)
  return status && status !== '就绪。' ? <div className={styles.desktopStatus} role="status">{status}</div> : null
}
