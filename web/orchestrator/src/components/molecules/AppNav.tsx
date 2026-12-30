import { Link } from '@tanstack/react-router'

type AppNavProps = {
  readonly current: 'status' | 'work-items' | 'usage' | 'skills' | 'workflows' | 'delegate-workflows' | 'projects' | 'secrets' | 'webhooks'
}

export const AppNav = ({ current }: AppNavProps) => (
  <nav className="flex flex-wrap gap-4 text-sm">
    <Link
      to="/"
      className={current === 'status' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Status
    </Link>
    <Link
      to="/work-items"
      search={{ tab: 'board' }}
      className={current === 'work-items' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Work items
    </Link>
    <Link
      to="/usage"
      className={current === 'usage' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Usage
    </Link>
    <Link
      to="/skills"
      className={current === 'skills' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Skills
    </Link>
    <Link
      to="/workflows"
      className={current === 'workflows' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Workflows
    </Link>
    <Link
      to="/delegate-workflows"
      className={current === 'delegate-workflows' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Delegate workflows
    </Link>
    <Link
      to="/projects"
      className={current === 'projects' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Projects
    </Link>
    <Link
      to="/secrets"
      className={current === 'secrets' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Secrets
    </Link>
    <Link
      to="/webhooks"
      className={current === 'webhooks' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Webhooks
    </Link>
  </nav>
)
