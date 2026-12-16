import { Link } from '@tanstack/react-router'
import { secretScopeLabel } from '../../secrets/api'
import type { SecretSummary } from '../../secrets/types'

type SecretLibraryProps = {
  readonly items: readonly SecretSummary[]
  readonly emptyLabel?: string
}

export const SecretLibrary = ({
  items,
  emptyLabel = 'No secrets yet. Create one to make it available to node scripts.',
}: SecretLibraryProps) => {
  if (items.length === 0) {
    return (
      <p className="border border-line bg-surface px-5 py-6 text-sm text-muted">{emptyLabel}</p>
    )
  }

  return (
    <ul className="flex flex-col border border-line">
      {items.map((item) => (
        <li
          key={item.id}
          className="flex items-center justify-between gap-4 border-b border-line px-5 py-4 last:border-b-0 hover:bg-surface"
        >
          <Link
            to="/secrets/$secretId"
            params={{ secretId: item.id }}
            className="flex min-w-0 flex-1 items-center justify-between gap-4"
          >
            <span className="text-fg">{item.name}</span>
            <span className="text-xs text-muted">{secretScopeLabel(item)}</span>
          </Link>
        </li>
      ))}
    </ul>
  )
}
