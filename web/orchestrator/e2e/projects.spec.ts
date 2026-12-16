import { expect, test, type Page, type Route } from '@playwright/test'

type Repository = {
  id: string
  name: string
  url: string
  defaultBranch: string
}

type Project = {
  id: string
  name: string
  description: string
  isArchived: boolean
  repositoryIds: string[]
}

test('register a repository, create a project, and link them', async ({ page }) => {
  const server = await fulfillProjects(page)

  await page.goto('/projects/repositories')
  await page.getByRole('button', { name: 'Register repository' }).click()
  await page.getByLabel('Name').fill('Server')
  await page.getByLabel('URL').fill('https://git.example.com/server.git')
  await page.getByRole('button', { name: 'Register', exact: true }).click()
  await expect(page.getByText('https://git.example.com/server.git @ main')).toBeVisible()
  expect(server.repositories).toHaveLength(1)

  await page
    .getByRole('navigation', { name: 'Projects section' })
    .getByRole('link', { name: 'Projects', exact: true })
    .click()
  await page.getByRole('button', { name: 'New project' }).click()
  await page.getByLabel('Name').fill('Bifrost')
  await page.getByRole('button', { name: 'Create project' }).click()
  await expect(page.getByRole('heading', { name: 'Bifrost' })).toBeVisible()
  await expect(page.getByText('No repositories linked.')).toBeVisible()

  await page.getByLabel('Link a repository').selectOption({ label: 'Server · https://git.example.com/server.git' })
  await page.getByRole('button', { name: 'Link', exact: true }).click()
  await expect(page.getByText('No repositories linked.')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Unlink' })).toBeVisible()
  expect(server.projects[0]?.repositoryIds).toEqual([server.repositories[0]?.id])
})

test('archived projects are hidden until shown', async ({ page }) => {
  await fulfillProjects(page, {
    projects: [
      { id: 'p1', name: 'Active', description: '', isArchived: false, repositoryIds: [] },
      { id: 'p2', name: 'Retired', description: '', isArchived: true, repositoryIds: [] },
    ],
  })

  await page.goto('/projects')
  await expect(page.getByText('Active')).toBeVisible()
  await expect(page.getByText('Retired')).toHaveCount(0)
  await page.getByLabel('Show archived').check()
  await expect(page.getByText('Retired')).toBeVisible()
})

const fulfillProjects = async (
  page: Page,
  initial: { readonly projects?: Project[]; readonly repositories?: Repository[] } = {},
): Promise<{ readonly projects: Project[]; readonly repositories: Repository[] }> => {
  const projects = initial.projects ?? []
  const repositories = initial.repositories ?? []
  const json = async (route: Route, body: unknown) => {
    await route.fulfill({ status: 200, contentType: 'application/json', body: JSON.stringify(body) })
  }
  const noContent = async (route: Route) => {
    await route.fulfill({ status: 204 })
  }
  const postedBody = (route: Route) =>
    route.request().postDataJSON() as Record<string, string>

  await page.route('**/list-projects', async (route) => {
    const { includeArchived } = route.request().postDataJSON() as { includeArchived?: boolean }
    await json(route, {
      items: projects
        .filter((project) => includeArchived === true || !project.isArchived)
        .map((project) => ({ ...project, repositoryCount: project.repositoryIds.length })),
    })
  })
  await page.route('**/get-project/*', async (route) => {
    const id = route.request().url().split('/').pop()
    const project = projects.find((candidate) => candidate.id === id)
    if (project === undefined) {
      await route.fulfill({ status: 404, contentType: 'application/json', body: '{}' })
      return
    }
    await json(route, project)
  })
  await page.route('**/create-project', async (route) => {
    const body = postedBody(route)
    projects.push({
      id: body['id'] ?? '',
      name: body['name'] ?? '',
      description: body['description'] ?? '',
      isArchived: false,
      repositoryIds: [],
    })
    await noContent(route)
  })
  await page.route('**/link-repository', async (route) => {
    const body = postedBody(route)
    projects.find((project) => project.id === body['projectId'])?.repositoryIds.push(
      body['repositoryId'] ?? '',
    )
    await noContent(route)
  })
  await page.route('**/list-repositories', async (route) => {
    await json(route, { items: repositories })
  })
  await page.route('**/list-secrets', async (route) => {
    await json(route, { items: [] })
  })
  await page.route('**/register-repository', async (route) => {
    const body = postedBody(route)
    repositories.push({
      id: body['id'] ?? '',
      name: body['name'] ?? '',
      url: body['url'] ?? '',
      defaultBranch: body['defaultBranch'] ?? 'main',
    })
    await noContent(route)
  })

  return { projects, repositories }
}
