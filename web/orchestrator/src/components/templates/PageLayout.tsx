import type { ReactNode } from 'react'
import { AppNav } from '../molecules/AppNav'
import { BrandMark } from '../molecules/BrandMark'

type PageLayoutProps = {
  readonly title: string
  readonly subtitle: string
  readonly current: 'status' | 'work-items' | 'usage' | 'skills' | 'workflows' | 'delegate-workflows' | 'projects' | 'secrets' | 'webhooks'
  readonly actions?: ReactNode
  readonly wide?: boolean
  readonly fit?: boolean
  readonly children: ReactNode
}

export const PageLayout = ({
  title,
  subtitle,
  current,
  actions,
  wide = false,
  fit = false,
  children,
}: PageLayoutProps) => (
  <main
    className={`mx-auto flex w-full flex-col px-6 ${wide ? 'max-w-none gap-6 py-6' : 'max-w-7xl gap-10 py-12'} ${
      fit ? 'split:h-screen split:overflow-hidden' : ''
    }`}
  >
    <header className="flex shrink-0 flex-col gap-4">
      <BrandMark />
      <AppNav current={current} />
      <div className="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
        <div className="flex flex-col gap-2">
          <h1 className="text-3xl font-medium tracking-tight text-fg">{title}</h1>
          <p className="text-sm text-muted">{subtitle}</p>
        </div>
        {actions}
      </div>
    </header>
    <div
      className={`flex flex-col ${wide ? 'gap-4' : 'gap-8'} ${fit ? 'split:min-h-0 split:flex-1' : ''}`}
    >
      {children}
    </div>
  </main>
)
