# Contratos — 029

## Corrección de persona (cuerpo común)

```json
"person": {                // opcional; ausente = no se toca la persona
  "data": { /* PersonInput, igual que PUT /api/core/people/{id} */ },
  "version": "638..."      // opcional; la de GET /api/core/people/{id}
}
```

## Rutas

| Ruta | Permiso de la ruta | Cuerpo |
|---|---|---|
| `PUT /api/core/associates/{id}/with-person` | `Core.Associates.Update` | `{ person?, associate: UpdateAssociate, associateVersion? }` |
| `POST /api/core/associates/for-person` | `Core.Associates.Create` | `{ person?, associate: RegisterAssociate }` |
| `PUT /api/payroll/employees/{id}/with-person` | `Payroll.Employees.Update` | `{ person?, employee: UpdateEmployee, employeeVersion? }` |
| `POST /api/payroll/employees/for-person` | `Payroll.Employees.Create` | `{ person?, employee: RegisterEmployee }` |
| `PUT /api/inventory/salespeople/{id}/with-person` | `Inventory.Salespeople.Manage` + `Idempotency-Key` | `{ person?, salesperson: { salespersonType, appliesCommission }, salespersonVersion?, reason? }` |
| `POST /api/inventory/salespeople/for-person` | `Inventory.Salespeople.Manage` + `Idempotency-Key` | `{ person?, personPublicId, salespersonType, appliesCommission }` |

Con `person`, el handler exige además `Core.People.Update`.

## Errores nuevos

- `Person.UpdateNotAllowed` (403): vino corrección sin el permiso.
- `Person.ChangedMeanwhile` (409): la persona cambió desde que se leyó.
- `Associate.ChangedMeanwhile`, `Employee.ChangedMeanwhile`, `Salesperson.ChangedMeanwhile` (409): el rol cambió.

Los demás, los de siempre (`Person.TaxIdDuplicate`, `Person.TaxIdDeleted`, `Person.CityNotFound`, validación con `Person.*`).

## Campo nuevo en lecturas

`version` (texto) en `GET /api/core/people/{id}` (`PersonEditDto`), `/api/core/associates/{id}`, `/api/payroll/employees/{id}` y la fila de vendedor.
