import { Outlet, createFileRoute } from '@tanstack/react-router'

export const Route = createFileRoute('/webhooks')({
  component: () => <Outlet />,
})
