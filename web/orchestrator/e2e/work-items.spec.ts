import { expect, test, type Page, type Route } from '@playwright/test'

const pendingId = '11111111-1111-1111-1111-111111111111'
const pausedId = '22222222-2222-2222-2222-222222222222'
const progressId = '33333333-3333-3333-3333-333333333333'
const doneId = '44444444-4444-4444-4444-444444444444'
const failedId = '55555555-5555-5555-5555-555555555555'
const canceledId = '66666666-6666-6666-6666-666666666666'
const holderId = 'aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee'

test('board columns show work items by status', async ({ page }) => {
  await fulfillBoard(page, {
    pending: [{ id: pendingId, status: 'pending', holderId: null }],
    active: [
      { id: pausedId, status: 'needs-attention', holderId },
      { id: progressId, status: 'executing', holderId: null },
    ],
    terminal: [
      { id: doneId, status: 'succeeded', holderId: null },
      { id: failedId, status: 'failed', holderId: null },
      { id: canceledId, status: 'canceled', holderId: null },
    ],
  })
  await page.goto('/work-items')
  await expect(page.getByText('Pending', { exact: true })).toBeVisible()
  await expect(page.getByText('11111111')).toBeVisible()
  await expect(page.getByText('22222222')).toBeVisible()
  await expect(page.getByText('33333333')).toBeVisible()
  await expect(page.getByText('44444444')).toBeVisible()
  await expect(page.getByText('55555555')).toBeVisible()
  await expect(page.getByText('66666666')).toHaveCount(0)
})

test('canceled subtab shows canceled items', async ({ page }) => {
  await fulfillBoard(page, {
    pending: [],
    active: [],
    terminal: [{ id: canceledId, status: 'canceled', holderId: null }],
  })
  await page.goto('/work-items')
  await page.getByRole('button', { name: 'Canceled' }).click()
  await expect(page.getByText('66666666')).toBeVisible()
  await expect(page.getByText('In progress')).toHaveCount(0)
})

test('hide all removes done items after confirmation', async ({ page }) => {
  await fulfillBoard(page, {
    pending: [],
    active: [],
    terminal: [
      { id: doneId, status: 'succeeded', holderId: null },
      { id: failedId, status: 'failed', holderId: null },
    ],
  })
  await page.route('**/hide-tracked-work-item', async (route: Route) => {
    await route.fulfill({ status: 204 })
  })
  await page.goto('/work-items')
  await expect(page.getByText('44444444')).toBeVisible()
  await page.getByRole('button', { name: 'Hide all' }).click()
  const dialog = page.getByRole('dialog')
  await expect(dialog).toBeVisible()
  await dialog.getByRole('button', { name: 'Hide all' }).click()
  await expect(page.getByText('44444444')).toHaveCount(0)
  await expect(page.getByText('55555555')).toBeVisible()
})

const fulfillBoard = async (
  page: Page,
  data: {
    readonly pending: readonly TrackedWorkItem[]
    readonly active: readonly TrackedWorkItem[]
    readonly terminal: readonly TrackedWorkItem[]
  },
): Promise<void> => {
  await page.route('**/list-pending-tracked-work-items', async (route: Route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ items: data.pending }),
    })
  })
  await page.route('**/list-active-tracked-work-items', async (route: Route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ items: data.active }),
    })
  })
  await page.route('**/list-terminal-tracked-work-items', async (route: Route) => {
    await route.fulfill({
      status: 200,
      contentType: 'application/json',
      body: JSON.stringify({ items: data.terminal }),
    })
  })
}

type TrackedWorkItem = {
  readonly id: string
  readonly status: string
  readonly holderId: string | null
}
