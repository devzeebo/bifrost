import { Outlet, createFileRoute } from '@tanstack/react-router'

export const Route = createFileRoute('/delegate-workflows')({
  component: () => <Outlet />,
})
