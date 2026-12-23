import '@testing-library/jest-dom/vitest'

// jsdom no trae las ventanas nativas (<dialog>): lo mínimo que usan las pantallas. Escape, el foco y el fondo los prueba Playwright.
HTMLDialogElement.prototype.showModal = function mostrar() {
  this.setAttribute('open', '')
}
HTMLDialogElement.prototype.close = function cerrar() {
  if (!this.hasAttribute('open')) return
  this.removeAttribute('open')
  this.dispatchEvent(new Event('close'))
}
