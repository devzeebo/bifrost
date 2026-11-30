import { expect, test, type Page, type Route } from '@playwright/test'

const nodeId = 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee'

test('reachable poll shows the orchestrator and the worker', async ({ page }) => {
  await fulfillCluster(page, {
    workers: [
      {
        id: nodeId,
        isAvailable: true,
        isOnline: true,
        lastHeartbeatAt: new Date().toISOString(),
      },
    ],
  })
  await page.goto('/')
  await expect(page.getByText('Reachable', { exact: true })).toBeVisible()
  await expect(page.getByText('aaaaaaaa')).toBeVisible()
  await expect(page.getByText('Online', { exact: true })).toBeVisible()
  await expect(page.getByText('Available', { exact: true })).toBeVisible()
})

test('failed poll shows the orchestrator as unreachable', async ({ page }) => {
  await page.route('**/list-worker-nodes', async (route) => {
    await route.abort()
  })
  const poll = page.waitForRequest('**/list-worker-nodes')
  await page.goto('/')
  await poll
  await expect(page.getByText('Unreachable', { exact: true })).toBeVisible()
  await expect(page.getByText('Reachable', { exact: true })).toHaveCount(0)
})

test('empty worker list says none are registered', async ({ page }) => {
  await fulfillCluster(page, { workers: [] })
  await page.goto('/')
  await expect(page.getByText('Reachable', { exact: true })).toBeVisible()
  await expect(page.getByText('No worker nodes are registered.')).toBeVisible()
})

test('status page does not show work item queues', async ({ page }) => {
  await fulfillCluster(page, {
    workers: [
      {
        id: nodeId,
        isAvailable: true,
        isOnline: true,
        lastHeartbeatAt: new Date().toISOString(),
      },
    ],
  })
  await page.goto('/')
  await expect(page.getByText('Reachable', { exact: true })).toBeVisible()
  await expect(page.getByText('Pending queue')).toHaveCount(0)
  await expect(page.getByText('Held work')).toHaveCount(0)
  await expect(page.getByText('Recent history')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Create workflow work item' })).toHaveCount(0)
})

const fulfillCluster = async (
  page: Page,
  data: {
    readonly workers: readonly WorkerNode[]
  },
): Promise<void> => {
  await page.route('**/list-worker-nodes', async (route: Route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify(data.workers),
    })
  })
}

type WorkerNode = {
  readonly id: string
  readonly isAvailable: boolean
  readonly isOnline: boolean
  readonly lastHeartbeatAt: string | null
}
