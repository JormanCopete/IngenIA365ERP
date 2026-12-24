import { expect, test, type Page } from '@playwright/test'
import { instalarCanalFalso } from './canalFalso'

// Feature 039, M1 (US1, US2, US12): lo mismo en el navegador del computador y en el del teléfono.

async function ingresar(page: Page) {
  await page.goto('/ingreso')
  await page.evaluate(() => fetch('/api/v1/activation/complete', { method: 'POST', body: JSON.stringify({ acceptances: [1, 2] }) }))
}

test('la zona pública se ve sin ingresar y lleva a una página informativa', async ({ page }) => {
  await instalarCanalFalso(page)
  await page.goto('/')
  await expect(page.getByRole('banner')).toContainText('Cuenta365')
  await expect(page.getByRole('link', { name: 'Ingresa con tu documento' })).toBeVisible()
  await page.getByRole('link', { name: 'Quiénes somos' }).click()
  await expect(page.getByRole('heading', { name: 'Quiénes somos', level: 1 })).toBeVisible()
  await expect(page.getByText('entidades', { exact: true })).toBeVisible()
})

test('el menú trae las opciones de la entidad; un enlace avisa antes de salir y Escape se queda', async ({ page }) => {
  const canal = await instalarCanalFalso(page)
  await ingresar(page)
  await page.goto('/')
  await expect(page.getByRole('heading', { name: 'Hola, Ana' })).toBeVisible()

  const barra = page.getByRole('navigation', { name: 'Accesos rápidos' })
  await expect(barra.getByRole('link')).toHaveText(['Inicio', 'Mis productos', 'Pagar en línea', 'Mis pagos', 'Menú'])
  await barra.getByRole('link', { name: 'Menú' }).click()
  await expect(page.getByText('Algo que esta versión no conoce')).toHaveCount(0)
  await expect(page.getByRole('link', { name: 'Educación financiera' })).toBeVisible()

  const enlace = page.getByRole('main').getByRole('button', { name: /Nuestra página/ })
  await enlace.click()
  const aviso = page.getByRole('dialog', { name: 'Vas a salir de Cuenta365' })
  await expect(aviso).toContainText('entidad.example')
  await page.keyboard.press('Escape')
  await expect(aviso).toHaveCount(0)
  await expect(enlace).toBeFocused()

  await page.getByRole('main').getByRole('link', { name: 'Horarios de atención' }).click()
  await expect(page.getByText('Sábados de 8 a 12')).toBeVisible()
  expect(canal.desconocidas).toEqual([])
})

test('con dos entidades elige, y al cambiar ve la marca y las opciones de la otra', async ({ page }) => {
  await instalarCanalFalso(page, { variasEntidades: true })
  await ingresar(page)
  await page.goto('/')
  await expect(page.getByRole('heading', { name: '¿Con qué entidad quieres continuar?' })).toBeVisible()
  await page.getByRole('button', { name: 'Entidad de Pruebas' }).click()
  await expect(page.getByRole('banner')).toContainText('Entidad de Pruebas')

  await page.getByRole('link', { name: 'Cambiar de entidad' }).click()
  await page.getByRole('button', { name: 'Fondo de Ejemplo' }).click()
  await expect(page.getByRole('banner')).toContainText('Fondo de Ejemplo')
  await expect(page.getByRole('navigation', { name: 'Accesos rápidos' }).getByRole('link')).toHaveText(['Inicio', 'Mis productos', 'Extractos y certificados', 'Menú'])
  await expect(page.getByRole('banner')).toHaveCSS('background-color', 'rgb(11, 93, 30)')

  await page.goto('/cooperativa/pagar')
  await expect(page.getByRole('heading', { name: 'Esta opción no está disponible' })).toBeVisible()
})

test('nada queda tapado por la barra ni se sale de la pantalla', async ({ page }) => {
  await instalarCanalFalso(page)
  await ingresar(page)
  await page.goto('/cooperativa')
  await expect(page.getByText('Aportes sociales')).toBeVisible()
  const sobra = await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)
  expect(sobra).toBeLessThanOrEqual(0)

  await page.evaluate(() => window.scrollTo(0, document.documentElement.scrollHeight))
  const lema = page.getByText('Aquí tú cuentas.')
  await expect(lema).toBeInViewport({ ratio: 1 })
  const debajo = await lema.evaluate((el) => {
    const r = el.getBoundingClientRect()
    return el.contains(document.elementFromPoint(r.left + r.width / 2, r.top + r.height / 2))
  })
  expect(debajo).toBe(true)
})
