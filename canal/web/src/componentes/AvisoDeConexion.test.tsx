import { act, render, screen } from '@testing-library/react'
import { onlineManager } from '@tanstack/react-query'
import { AvisoDeConexion } from './AvisoDeConexion'

describe('AvisoDeConexion (T021)', () => {
  afterEach(() => act(() => onlineManager.setOnline(true)))

  it('dice que no hay señal y se quita cuando vuelve', () => {
    render(<AvisoDeConexion />)
    expect(screen.getByRole('status')).toBeEmptyDOMElement()
    act(() => onlineManager.setOnline(false))
    expect(screen.getByRole('status')).toHaveTextContent('Sin conexión a internet')
    act(() => onlineManager.setOnline(true))
    expect(screen.getByRole('status')).toBeEmptyDOMElement()
  })
})
