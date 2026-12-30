import { expect, test, type Page } from '@playwright/test'
import { instalarCanalFalso } from './canalFalso'

// Feature 039, M2 (US3, US4, US5, US7): la cuenta gratuita y «Mis finanzas», en computador y en teléfono.

const CLAVE = 'Cafetal2026x'

async function conCuentaGratuita(page: Page) {
  await page.goto('/ingreso')
  await page.evaluate(() => fetch('/api/v1/register/complete', { method: 'POST', body: '{}' }))
}

const sobraALoAncho = (page: Page) => page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)

test('de la zona pública a registrar el primer gasto, sin entidad ni documento', async ({ page }) => {
  const canal = await instalarCanalFalso(page)
  await page.goto('/')
  await page.getByRole('link', { name: 'Crea tu cuenta gratis' }).click()
  await page.getByLabel('Correo').fill('ana@correo.test')
  await page.getByRole('button', { name: 'Continuar' }).click()
  await page.getByLabel('Código').fill('123456')
  await page.getByRole('button', { name: 'Continuar' }).click()
  await page.getByLabel('Nombres').fill('Ana')
  await page.getByLabel('Clave', { exact: true }).fill(CLAVE)
  await page.getByLabel('Repite la clave').fill(CLAVE)
  for (const casilla of await page.getByRole('checkbox').all()) await casilla.check()
  await page.getByRole('button', { name: 'Crear mi cuenta' }).click()

  await expect(page.getByRole('heading', { name: 'Mis finanzas' })).toBeVisible()
  await page.getByRole('button', { name: 'Gasto', exact: true }).click()
  await expect(page.getByLabel('Valor')).toBeFocused()
  await page.keyboard.type('48500')
  await page.getByRole('radio', { name: 'Restaurantes' }).check()
  await page.getByRole('button', { name: 'Guardar' }).click()
  await expect(page.getByRole('button', { name: /Restaurantes.*48\.500/ })).toBeVisible()
  expect(canal.finanzas.movimientos).toHaveLength(1)
  expect(canal.desconocidas).toEqual([])
})

test('corregir un dígito en la mitad del valor no mueve el cursor', async ({ page }) => {
  await instalarCanalFalso(page)
  await conCuentaGratuita(page)
  await page.goto('/finanzas')
  await page.getByRole('button', { name: 'Ingreso', exact: true }).click()
  const valor = page.getByLabel('Valor')
  await valor.pressSequentially('1250000')
  await expect(valor).toHaveValue('1.250.000')
  for (let i = 0; i < 4; i++) await page.keyboard.press('ArrowLeft') // 1.250|.000
  await page.keyboard.press('Backspace')
  await page.keyboard.type('7')
  await expect(valor).toHaveValue('1.257.000')
  await page.keyboard.type('x')
  await page.keyboard.type('9')
  await expect(valor).toHaveValue('12.579.000')

  await page.keyboard.press('Escape')
  await expect(page.getByRole('dialog')).toHaveCount(0)
  await expect(page.getByRole('button', { name: 'Ingreso', exact: true })).toBeFocused()
})

test('las cinco pantallas caben en un teléfono angosto y nada queda tapado', async ({ page }) => {
  const canal = await instalarCanalFalso(page)
  canal.finanzas.registrar(
    { dias: 0, kind: 'expense', amount: 123_456_789, categoryId: 'telefono', note: 'Una nota larga para ver cómo se parte en un teléfono angosto' },
    { dias: 1, kind: 'income', amount: 999_999_999, categoryId: 'salario' })
  canal.finanzas.poner('budgets', [{ id: 'p1', categoryId: 'telefono', period: 'monthly', amount: 200_000_000, alertPercent: 80 }])
  canal.finanzas.poner('recurrences', [{
    id: 'r1', kind: 'expense', amount: 950_000, accountId: 'efectivo', toAccountId: null, categoryId: 'vivienda', note: 'Arriendo', frequency: 'monthly',
    mode: 'auto', startsOn: '2026-12-05', endsOn: null, nextOn: '2027-01-05', isActive: true,
  }])
  await page.setViewportSize({ width: 360, height: 640 })
  await conCuentaGratuita(page)
  await page.goto('/finanzas')

  const barra = page.getByRole('navigation', { name: 'Mis finanzas' })
  for (const [nombre, titulo] of [
    ['Resumen', 'Mis finanzas'], ['Movimientos', 'Movimientos'], ['Presupuestos', 'Presupuestos'], ['Recurrentes', 'Recurrentes'],
    ['Ajustes', 'Ajustes de Mis finanzas'],
  ] as const) {
    const enlace = barra.getByRole('link', { name: nombre })
    await enlace.click()
    await expect(page.getByRole('heading', { name: titulo, level: 1 })).toBeVisible()
    await expect(enlace).toHaveAttribute('aria-current', 'page')
    await expect(page.getByText('Cargando')).toHaveCount(0)
    expect(await sobraALoAncho(page), nombre).toBeLessThanOrEqual(0)
    // El nombre de cada pestaña se lee entero.
    expect(await enlace.evaluate((el) => el.scrollWidth - el.clientWidth), nombre).toBeLessThanOrEqual(0)
  }

  // «Guardar» siempre a la vista, aunque el formulario no quepa.
  await barra.getByRole('link', { name: 'Resumen' }).click()
  await page.getByRole('button', { name: 'Gasto', exact: true }).click()
  await expect(page.getByRole('button', { name: 'Guardar' })).toBeInViewport({ ratio: 1 })
  const ventana = page.getByRole('dialog')
  expect(await ventana.evaluate((el) => el.scrollWidth - el.clientWidth)).toBeLessThanOrEqual(0)
})

test('al vencer la sesión, Mis finanzas sigue y la entidad pide la clave', async ({ page }) => {
  const canal = await instalarCanalFalso(page)
  await page.goto('/ingreso')
  await page.evaluate(() => fetch('/api/v1/activation/complete', { method: 'POST', body: JSON.stringify({ acceptances: [1, 2] }) }))
  await page.goto('/finanzas')
  // Quien activó con su documento acepta aquí los textos de Cuenta365, la primera vez.
  await expect(page.getByRole('button', { name: 'Aceptar y seguir' })).toBeVisible()
  for (const casilla of await page.getByRole('checkbox').all()) await casilla.check()
  await page.getByRole('button', { name: 'Aceptar y seguir' }).click()
  await expect(page.getByRole('region', { name: 'Balance del período' })).toBeVisible()

  canal.bajarALoPersonal()
  await page.reload()
  await expect(page.getByRole('region', { name: 'Balance del período' })).toBeVisible()
  await page.getByRole('link', { name: 'Ir a mi entidad' }).click()
  await expect(page.getByRole('heading', { name: 'Escribe tu clave para seguir' })).toBeVisible()
  await page.getByLabel('Clave').fill('otra')
  await page.getByRole('button', { name: 'Seguir' }).click()
  await expect(page.getByRole('alert')).toContainText('La clave no es correcta.')
  await page.getByLabel('Clave').fill(CLAVE)
  await page.getByRole('button', { name: 'Seguir' }).click()
  await expect(page.getByRole('banner')).toContainText('Entidad de Pruebas')
})

test('eliminar la cuenta dice la fecha; quien vuelve antes la conserva', async ({ page }) => {
  const canal = await instalarCanalFalso(page)
  await conCuentaGratuita(page)
  await page.goto('/perfil')
  await page.getByRole('link', { name: 'Eliminar mi cuenta' }).click()
  await page.getByLabel('Clave').fill(CLAVE)
  await page.getByRole('button', { name: 'Eliminar mi cuenta' }).click()
  await expect(page.getByRole('heading', { name: 'Recibimos tu solicitud' })).toBeVisible()
  await expect(page.getByRole('link', { name: 'Menú' })).toHaveCount(0)

  await conCuentaGratuita(page)
  await page.goto('/finanzas')
  await expect(page.getByRole('heading', { name: 'Tu cuenta se va a eliminar' })).toBeVisible()
  await page.getByRole('button', { name: 'Conservar mi cuenta' }).click()
  await expect(page.getByRole('region', { name: 'Balance del período' })).toBeVisible()
  expect(canal.desconocidas).toEqual([])
})
