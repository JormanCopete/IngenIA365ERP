-- Mis finanzas (feature 039, M2; FR-022 a FR-030). Todo va por account_id: la llave es (cuenta, id) y un id ajeno no aparece.

-- name: LockAccount :one
-- La fila de la cuenta manda sobre lo suyo: dos cambios de la misma persona van uno detrás del otro, y ninguno cae en una cuenta que se
-- está uniendo o eliminando.
SELECT * FROM accounts WHERE id = @id FOR NO KEY UPDATE;

-- name: CountFinAccounts :one
SELECT count(*) FROM fin_accounts WHERE account_id = @account_id;

-- name: ListFinAccounts :many
-- El saldo se suma siempre: inicial, más ingresos y traslados que llegan, menos gastos y traslados que salen.
SELECT a.id, a.name, a.kind, a.opening_balance, a.include_in_balance, a.is_default, a.archived_at,
    (a.opening_balance + coalesce(m.neto, 0))::bigint AS balance
FROM fin_accounts a
LEFT JOIN LATERAL (
    SELECT sum(CASE
        WHEN e.kind = 'income' THEN e.amount
        WHEN e.kind = 'transfer' AND e.to_account_id = a.id THEN e.amount
        ELSE -e.amount END) AS neto
    FROM fin_entries e
    WHERE e.account_id = a.account_id AND (e.fin_account_id = a.id OR e.to_account_id = a.id)
) m ON true
WHERE a.account_id = @account_id
ORDER BY (a.archived_at IS NOT NULL), a.is_default DESC, a.created_at, a.id;

-- name: GetFinAccount :one
SELECT * FROM fin_accounts WHERE account_id = @account_id AND id = @id;

-- name: InsertInitialFinAccount :exec
INSERT INTO fin_accounts (account_id, id, name, kind, is_default, created_at, updated_at)
VALUES (@account_id, @id, @name, @kind, true, @at::timestamptz, @at::timestamptz)
ON CONFLICT DO NOTHING;

-- name: UpsertFinAccount :exec
INSERT INTO fin_accounts (account_id, id, name, kind, opening_balance, include_in_balance, is_default, archived_at, created_at, updated_at)
VALUES (@account_id, @id, @name, @kind, @opening_balance, @include_in_balance, @is_default, @archived_at, @at::timestamptz, @at::timestamptz)
ON CONFLICT (account_id, id) DO UPDATE SET
    name = EXCLUDED.name, kind = EXCLUDED.kind, opening_balance = EXCLUDED.opening_balance, include_in_balance = EXCLUDED.include_in_balance,
    is_default = EXCLUDED.is_default, archived_at = EXCLUDED.archived_at, updated_at = EXCLUDED.updated_at;

-- name: ClearDefaultFinAccount :exec
UPDATE fin_accounts SET is_default = false, updated_at = @at::timestamptz WHERE account_id = @account_id AND is_default AND id <> @except_id;

-- name: DeleteFinAccount :execrows
DELETE FROM fin_accounts WHERE account_id = @account_id AND id = @id;

-- name: FinAccountUse :one
SELECT
    EXISTS (SELECT 1 FROM fin_entries e WHERE e.account_id = @account_id AND (e.fin_account_id = @id OR e.to_account_id = @id)) AS has_entries,
    EXISTS (SELECT 1 FROM fin_recurrences r WHERE r.account_id = @account_id AND (r.fin_account_id = @id OR r.to_account_id = @id)) AS has_recurrences,
    EXISTS (SELECT 1 FROM fin_recurrences r WHERE r.account_id = @account_id AND (r.fin_account_id = @id OR r.to_account_id = @id) AND r.is_active)
        AS has_active_recurrences;

-- name: CountFinCategories :one
SELECT count(*) FROM fin_categories WHERE account_id = @account_id;

-- name: ListFinCategories :many
SELECT * FROM fin_categories WHERE account_id = @account_id ORDER BY (archived_at IS NOT NULL), kind, created_at, id;

-- name: GetFinCategory :one
SELECT * FROM fin_categories WHERE account_id = @account_id AND id = @id;

-- name: InsertInitialFinCategory :exec
INSERT INTO fin_categories (account_id, id, kind, name, icon, color, system_code, created_at, updated_at)
VALUES (@account_id, @id, @kind, @name, @icon, @color, @system_code, @at::timestamptz, @at::timestamptz)
ON CONFLICT DO NOTHING;

-- name: UpsertFinCategory :exec
INSERT INTO fin_categories (account_id, id, kind, name, icon, color, archived_at, created_at, updated_at)
VALUES (@account_id, @id, @kind, @name, @icon, @color, @archived_at, @at::timestamptz, @at::timestamptz)
ON CONFLICT (account_id, id) DO UPDATE SET
    name = EXCLUDED.name, icon = EXCLUDED.icon, color = EXCLUDED.color, archived_at = EXCLUDED.archived_at, updated_at = EXCLUDED.updated_at;

-- name: DeleteFinCategory :execrows
DELETE FROM fin_categories WHERE account_id = @account_id AND id = @id;

-- name: FinCategoryUse :one
SELECT
    EXISTS (SELECT 1 FROM fin_entries e WHERE e.account_id = @account_id AND e.category_id = @id) AS has_entries,
    EXISTS (SELECT 1 FROM fin_budgets b WHERE b.account_id = @account_id AND b.category_id = @id) AS has_budgets,
    EXISTS (SELECT 1 FROM fin_recurrences r WHERE r.account_id = @account_id AND r.category_id = @id) AS has_recurrences,
    EXISTS (SELECT 1 FROM fin_recurrences r WHERE r.account_id = @account_id AND r.category_id = @id AND r.is_active) AS has_active_recurrences;

-- name: CountFinEntries :one
SELECT count(*) FROM fin_entries WHERE account_id = @account_id;

-- name: GetFinEntry :one
SELECT * FROM fin_entries WHERE account_id = @account_id AND id = @id;

-- name: UpsertFinEntry :exec
INSERT INTO fin_entries (account_id, id, kind, amount, entry_date, fin_account_id, to_account_id, category_id, note, created_at, updated_at)
VALUES (@account_id, @id, @kind, @amount, @entry_date, @fin_account_id, @to_account_id, @category_id, @note, @at::timestamptz, @at::timestamptz)
ON CONFLICT (account_id, id) DO UPDATE SET
    kind = EXCLUDED.kind, amount = EXCLUDED.amount, entry_date = EXCLUDED.entry_date, fin_account_id = EXCLUDED.fin_account_id,
    to_account_id = EXCLUDED.to_account_id, category_id = EXCLUDED.category_id, note = EXCLUDED.note, updated_at = EXCLUDED.updated_at;

-- name: InsertRecurringFinEntry :execrows
-- El id sale del recurrente y la fecha: correr el trabajo dos veces no lo repite.
INSERT INTO fin_entries (account_id, id, kind, amount, entry_date, fin_account_id, to_account_id, category_id, note, recurrence_id, created_at, updated_at)
VALUES (@account_id, @id, @kind, @amount, @entry_date, @fin_account_id, @to_account_id, @category_id, @note, @recurrence_id::uuid, @at::timestamptz, @at::timestamptz)
ON CONFLICT (account_id, id) DO NOTHING;

-- name: DeleteFinEntry :execrows
DELETE FROM fin_entries WHERE account_id = @account_id AND id = @id;

-- name: ListFinEntries :many
-- De la más nueva a la más vieja. counts: si suma en las cifras del período.
SELECT sqlc.embed(e), (e.kind <> 'transfer' AND a.include_in_balance)::boolean AS counts
FROM fin_entries e
JOIN fin_accounts a ON a.account_id = e.account_id AND a.id = e.fin_account_id
LEFT JOIN fin_categories c ON c.account_id = e.account_id AND c.id = e.category_id
WHERE e.account_id = @account_id
  AND (sqlc.narg('desde')::date IS NULL OR e.entry_date >= sqlc.narg('desde')::date)
  AND (sqlc.narg('hasta')::date IS NULL OR e.entry_date <= sqlc.narg('hasta')::date)
  AND (sqlc.narg('kind')::text IS NULL OR e.kind = sqlc.narg('kind')::text)
  AND (sqlc.narg('fin_account_id')::uuid IS NULL OR e.fin_account_id = sqlc.narg('fin_account_id')::uuid OR e.to_account_id = sqlc.narg('fin_account_id')::uuid)
  AND (sqlc.narg('category_id')::uuid IS NULL OR e.category_id = sqlc.narg('category_id')::uuid)
  AND (sqlc.narg('patron')::text IS NULL OR e.note ILIKE sqlc.narg('patron')::text OR c.name ILIKE sqlc.narg('patron')::text)
  AND (sqlc.narg('antes_de_fecha')::date IS NULL
       OR (e.entry_date, e.created_at, e.id) < (sqlc.narg('antes_de_fecha')::date, sqlc.narg('antes_de_creado')::timestamptz, sqlc.narg('antes_de_id')::uuid))
ORDER BY e.entry_date DESC, e.created_at DESC, e.id DESC
LIMIT @tope;

-- name: FinTotals :many
-- La única consulta de las cifras del período (FR-025): los totales se suman de estas filas. Sin traslados ni cuentas fuera del balance.
SELECT e.kind, e.category_id, sum(e.amount)::bigint AS total, count(*) AS cantidad
FROM fin_entries e
JOIN fin_accounts a ON a.account_id = e.account_id AND a.id = e.fin_account_id
WHERE e.account_id = @account_id AND e.kind <> 'transfer' AND a.include_in_balance
  AND (sqlc.narg('desde')::date IS NULL OR e.entry_date >= sqlc.narg('desde')::date)
  AND (sqlc.narg('hasta')::date IS NULL OR e.entry_date <= sqlc.narg('hasta')::date)
GROUP BY e.kind, e.category_id
ORDER BY total DESC, e.category_id;

-- name: CountFinBudgets :one
SELECT count(*) FROM fin_budgets WHERE account_id = @account_id;

-- name: ListFinBudgets :many
SELECT * FROM fin_budgets WHERE account_id = @account_id ORDER BY (category_id IS NOT NULL), created_at, id;

-- name: GetFinBudget :one
SELECT * FROM fin_budgets WHERE account_id = @account_id AND id = @id;

-- name: OtherFinBudgetExists :one
SELECT EXISTS (
    SELECT 1 FROM fin_budgets
    WHERE account_id = @account_id AND id <> @id AND period = @period AND category_id IS NOT DISTINCT FROM sqlc.narg('category_id')::uuid
) AS repetido;

-- name: UpsertFinBudget :exec
INSERT INTO fin_budgets (account_id, id, category_id, period, amount, alert_percent, created_at, updated_at)
VALUES (@account_id, @id, @category_id, @period, @amount, @alert_percent, @at::timestamptz, @at::timestamptz)
ON CONFLICT (account_id, id) DO UPDATE SET
    category_id = EXCLUDED.category_id, period = EXCLUDED.period, amount = EXCLUDED.amount, alert_percent = EXCLUDED.alert_percent,
    updated_at = EXCLUDED.updated_at;

-- name: DeleteFinBudget :execrows
DELETE FROM fin_budgets WHERE account_id = @account_id AND id = @id;

-- name: FinSpent :one
-- Lo gastado en un período, por categoría o en total: la misma regla de FinTotals.
SELECT coalesce(sum(e.amount), 0)::bigint AS gastado
FROM fin_entries e
JOIN fin_accounts a ON a.account_id = e.account_id AND a.id = e.fin_account_id
WHERE e.account_id = @account_id AND e.kind = 'expense' AND a.include_in_balance
  AND e.entry_date BETWEEN @desde::date AND @hasta::date
  AND (sqlc.narg('category_id')::uuid IS NULL OR e.category_id = sqlc.narg('category_id')::uuid);

-- name: InsertFinBudgetAlert :execrows
INSERT INTO fin_budget_alerts (account_id, budget_id, period_start, created_at)
VALUES (@account_id, @budget_id, @period_start, @at::timestamptz)
ON CONFLICT DO NOTHING;

-- name: CountFinRecurrences :one
SELECT count(*) FROM fin_recurrences WHERE account_id = @account_id;

-- name: ListFinRecurrences :many
SELECT * FROM fin_recurrences WHERE account_id = @account_id ORDER BY (NOT is_active), next_on NULLS LAST, created_at, id;

-- name: GetFinRecurrence :one
SELECT * FROM fin_recurrences WHERE account_id = @account_id AND id = @id;

-- name: UpsertFinRecurrence :exec
INSERT INTO fin_recurrences (account_id, id, kind, amount, fin_account_id, to_account_id, category_id, note, frequency, mode, starts_on, ends_on, next_on,
    is_active, created_at, updated_at)
VALUES (@account_id, @id, @kind, @amount, @fin_account_id, @to_account_id, @category_id, @note, @frequency, @mode, @starts_on, @ends_on, @next_on,
    @is_active, @at::timestamptz, @at::timestamptz)
ON CONFLICT (account_id, id) DO UPDATE SET
    kind = EXCLUDED.kind, amount = EXCLUDED.amount, fin_account_id = EXCLUDED.fin_account_id, to_account_id = EXCLUDED.to_account_id,
    category_id = EXCLUDED.category_id, note = EXCLUDED.note, frequency = EXCLUDED.frequency, mode = EXCLUDED.mode, starts_on = EXCLUDED.starts_on,
    ends_on = EXCLUDED.ends_on, next_on = EXCLUDED.next_on, is_active = EXCLUDED.is_active, updated_at = EXCLUDED.updated_at;

-- name: SetFinRecurrenceNext :exec
UPDATE fin_recurrences SET next_on = @next_on WHERE account_id = @account_id AND id = @id;

-- name: DeleteFinRecurrence :execrows
DELETE FROM fin_recurrences WHERE account_id = @account_id AND id = @id;

-- name: DueFinRecurrences :many
-- Lo que ya toca. Los que sólo recuerdan esperan a una hora razonable: nadie quiere el aviso a medianoche.
SELECT r.account_id, r.id
FROM fin_recurrences r
JOIN accounts a ON a.id = r.account_id
WHERE r.is_active AND r.next_on <= @hoy::date AND a.status = 'active' AND (r.mode = 'auto' OR @recordar::boolean)
ORDER BY r.next_on, r.account_id, r.id;
