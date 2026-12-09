import { Link } from '@tanstack/react-router'

type ProjectsSectionNavProps = {
  readonly active: 'projects' | 'repositories'
}

export const ProjectsSectionNav = ({ active }: ProjectsSectionNavProps) => (
  <nav aria-label="Projects section" className="flex flex-wrap gap-4 text-sm">
    <Link
      to="/projects"
      className={active === 'projects' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Projects
    </Link>
    <Link
      to="/projects/repositories"
      className={active === 'repositories' ? 'text-signal' : 'text-muted hover:text-fg'}
    >
      Repositories
    </Link>
  </nav>
)
