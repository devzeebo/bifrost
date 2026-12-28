export type CockpitGauge = {
  readonly id: string
  readonly label: string
  readonly count: number
  readonly tone: 'attention' | 'alert' | 'quiet'
}

type CockpitStatusStripProps = {
  readonly gauges: readonly CockpitGauge[]
  readonly onSelect: (id: string) => void
}

const litClass: Record<CockpitGauge['tone'], string> = {
  attention: 'border-gate bg-gate/10 text-gate',
  alert: 'border-alert bg-alert/10 text-alert',
  quiet: 'border-transparent text-muted',
}

export const CockpitStatusStrip = ({ gauges, onSelect }: CockpitStatusStripProps) => {
  const allClear = gauges.every((gauge) => gauge.tone === 'quiet' || gauge.count === 0)
  return (
    <nav
      aria-label="Work item status"
      className="flex flex-wrap items-center gap-2 border border-line bg-surface px-3 py-3"
    >
      {allClear ? (
        <span className="px-2 text-sm text-signal">All clear. Nothing needs you.</span>
      ) : null}
      {gauges.map((gauge) => {
        const lit = gauge.tone !== 'quiet' && gauge.count > 0
        if (allClear && gauge.tone === 'attention') {
          return null
        }
        return (
          <button
            key={gauge.id}
            type="button"
            onClick={() => onSelect(gauge.id)}
            className={`flex items-baseline gap-2 border px-3 py-1.5 text-xs tracking-[0.14em] uppercase hover:text-fg ${
              lit ? litClass[gauge.tone] : litClass.quiet
            }`}
          >
            <span className={`font-mono text-base tabular-nums ${lit ? '' : 'text-fg'}`}>
              {gauge.count}
            </span>
            <span>{gauge.label}</span>
          </button>
        )
      })}
    </nav>
  )
}
