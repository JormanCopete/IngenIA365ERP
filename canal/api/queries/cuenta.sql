-- La cuenta personal (feature 039, M2): textos de la plataforma, ligar el documento, unir cuentas y eliminarlas.

-- name: PendingPlatformTexts :many
-- Los textos vigentes de la plataforma que la cuenta no ha aceptado en esta versión.
SELECT t.kind, t.version, t.content FROM platform_legal_texts t
WHERE NOT EXISTS (
    SELECT 1 FROM legal_acceptances a
    WHERE a.account_id = @account_id AND a.tenant_id IS NULL AND a.kind = t.kind AND a.version >= t.version)
ORDER BY t.kind DESC;

-- name: PlatformLegalPending :one
-- Verdadero si le falta aceptar algún texto o decir que es mayor de edad.
SELECT (a.adult_declared_at IS NULL OR EXISTS (
    SELECT 1 FROM platform_legal_texts t
    WHERE NOT EXISTS (
        SELECT 1 FROM legal_acceptances l
        WHERE l.account_id = a.id AND l.tenant_id IS NULL AND l.kind = t.kind AND l.version >= t.version)))::boolean
FROM accounts a WHERE a.id = @account_id;

-- name: DeclareAdult :exec
UPDATE accounts SET adult_declared_at = @at::timestamptz, updated_at = now() WHERE id = @id AND adult_declared_at IS NULL;

-- name: AccountsWithDocumentByEmail :one
-- Hay una cuenta con documento que usa ese correo sólo como contacto (una pareja con un solo correo).
SELECT EXISTS (SELECT 1 FROM accounts WHERE lower(email) = @email::text AND document_type IS NOT NULL AND login_email IS NULL);

-- name: LinkAccountDocument :execrows
UPDATE accounts SET
    document_type = @document_type, document_number = @document_number, validating_tenant_id = @validating_tenant_id,
    first_names = @first_names, last_names = @last_names, email = coalesce(email, @email), mobile = coalesce(mobile, @mobile), updated_at = now()
WHERE id = @id AND document_type IS NULL AND status = 'active';

-- ------------------------------------------------------------------------------------------------------------------ unir --

-- name: MarkAccountMerged :exec
-- La que desaparece no conserva nada de la persona: lo suyo ya pasó a la otra.
UPDATE accounts SET
    status = 'merged', merged_into = @merged_into, first_names = 'Cuenta unida', last_names = '', document_type = NULL, document_number = NULL,
    validating_tenant_id = NULL, email = NULL, login_email = NULL, mobile = NULL, adult_declared_at = NULL, password_hash = repeat('-', 60),
    updated_at = now()
WHERE id = @id;

-- name: CompleteMergedAccount :exec
-- La que queda toma de la otra sólo lo que no tenía. El correo de ingreso viene con el de contacto: son el mismo (ck_accounts_correo).
UPDATE accounts SET
    email = CASE WHEN login_email IS NULL AND sqlc.narg('login_email')::text IS NOT NULL THEN sqlc.narg('login_email')::text ELSE email END,
    login_email = coalesce(login_email, sqlc.narg('login_email')::text), mobile = coalesce(mobile, @mobile),
    adult_declared_at = coalesce(adult_declared_at, @adult_declared_at), updated_at = now()
WHERE id = @id;

-- name: CopyPlatformAcceptances :exec
-- Las aceptaciones son sólo de anexar: las de la cuenta que se une se repiten en la que queda, con su fecha y su origen.
INSERT INTO legal_acceptances (id, account_id, tenant_id, kind, version, accepted_at, ip, user_agent)
SELECT gen_random_uuid(), @to_account::uuid, NULL, o.kind, o.version, o.accepted_at, o.ip, o.user_agent
FROM legal_acceptances o
WHERE o.account_id = @from_account::uuid AND o.tenant_id IS NULL
  AND NOT EXISTS (
      SELECT 1 FROM legal_acceptances x
      WHERE x.account_id = @to_account::uuid AND x.tenant_id IS NULL AND x.kind = o.kind AND x.version = o.version);

-- name: MoveNotificationPreferences :exec
INSERT INTO notification_preferences (account_id, kind, by_email, by_push, updated_at)
SELECT @to_account::uuid, o.kind, o.by_email, o.by_push, now() FROM notification_preferences o WHERE o.account_id = @from_account::uuid
ON CONFLICT (account_id, kind) DO NOTHING;

-- name: RevokeAllDevices :exec
UPDATE devices SET revoked_at = @at::timestamptz WHERE account_id = @account_id AND revoked_at IS NULL;

-- name: RevokeAllPushSubscriptions :exec
UPDATE push_subscriptions SET revoked_at = @at::timestamptz WHERE account_id = @account_id AND revoked_at IS NULL;

-- name: MergeFinAccountNames :exec
-- Dos cuentas con el mismo nombre no se distinguen: la que llega se marca.
UPDATE fin_accounts o SET name = left(o.name, 50) || ' (2)', updated_at = @at::timestamptz
WHERE o.account_id = @from_account::uuid
  AND EXISTS (SELECT 1 FROM fin_accounts d WHERE d.account_id = @to_account::uuid AND lower(d.name) = lower(o.name));

-- name: MergeFinDefaultAccount :exec
UPDATE fin_accounts o SET is_default = false, updated_at = @at::timestamptz
WHERE o.account_id = @from_account::uuid AND o.is_default
  AND EXISTS (SELECT 1 FROM fin_accounts d WHERE d.account_id = @to_account::uuid AND d.is_default);

-- name: MergeFinEntriesCategory :exec
-- Las categorías iniciales son las mismas en las dos: lo de la que llega pasa a la que ya estaba.
UPDATE fin_entries e SET category_id = d.id
FROM fin_categories o JOIN fin_categories d ON d.account_id = @to_account::uuid AND d.system_code = o.system_code
WHERE o.account_id = @from_account::uuid AND e.account_id = o.account_id AND e.category_id = o.id;

-- name: MergeFinRecurrencesCategory :exec
UPDATE fin_recurrences r SET category_id = d.id
FROM fin_categories o JOIN fin_categories d ON d.account_id = @to_account::uuid AND d.system_code = o.system_code
WHERE o.account_id = @from_account::uuid AND r.account_id = o.account_id AND r.category_id = o.id;

-- name: MergeFinBudgetsCategory :exec
UPDATE fin_budgets b SET category_id = d.id
FROM fin_categories o JOIN fin_categories d ON d.account_id = @to_account::uuid AND d.system_code = o.system_code
WHERE o.account_id = @from_account::uuid AND b.account_id = o.account_id AND b.category_id = o.id;

-- name: MergeFinDropCategories :exec
DELETE FROM fin_categories o
WHERE o.account_id = @from_account::uuid AND o.system_code IS NOT NULL
  AND EXISTS (SELECT 1 FROM fin_categories d WHERE d.account_id = @to_account::uuid AND d.system_code = o.system_code);

-- name: MergeFinDropBudgets :exec
-- Uno por categoría y período: se queda el de la cuenta que permanece.
DELETE FROM fin_budgets o
WHERE o.account_id = @from_account::uuid
  AND EXISTS (SELECT 1 FROM fin_budgets d
      WHERE d.account_id = @to_account::uuid AND d.period = o.period AND d.category_id IS NOT DISTINCT FROM o.category_id);

-- name: MoveFinAccounts :exec
UPDATE fin_accounts SET account_id = @to_account::uuid WHERE account_id = @from_account::uuid;

-- name: MoveFinCategories :exec
UPDATE fin_categories SET account_id = @to_account::uuid WHERE account_id = @from_account::uuid;

-- name: MoveFinEntries :execrows
UPDATE fin_entries SET account_id = @to_account::uuid WHERE account_id = @from_account::uuid;

-- name: MoveFinBudgets :exec
UPDATE fin_budgets SET account_id = @to_account::uuid WHERE account_id = @from_account::uuid;

-- name: MoveFinBudgetAlerts :exec
UPDATE fin_budget_alerts SET account_id = @to_account::uuid WHERE account_id = @from_account::uuid;

-- name: MoveFinRecurrences :exec
UPDATE fin_recurrences SET account_id = @to_account::uuid WHERE account_id = @from_account::uuid;

-- -------------------------------------------------------------------------------------------------------------- eliminar --

-- name: SetAccountStatus :execrows
UPDATE accounts SET status = @status, updated_at = now() WHERE id = @id AND status = @from_status;

-- name: InsertAccountDeletion :exec
INSERT INTO account_deletions (id, account_id, requested_at, due_at) VALUES (@id, @account_id, @requested_at, @due_at);

-- name: OpenAccountDeletion :one
SELECT * FROM account_deletions WHERE account_id = @account_id AND cancelled_at IS NULL AND completed_at IS NULL;

-- name: CancelAccountDeletion :execrows
UPDATE account_deletions SET cancelled_at = @at::timestamptz WHERE account_id = @account_id AND cancelled_at IS NULL AND completed_at IS NULL;

-- name: CompleteAccountDeletion :execrows
-- El plazo se vuelve a mirar: entre la lista y su turno pudo recuperarla y pedirlo otra vez, con un plazo nuevo.
UPDATE account_deletions SET completed_at = @at::timestamptz
WHERE account_id = @account_id AND due_at <= @at::timestamptz AND cancelled_at IS NULL AND completed_at IS NULL;

-- name: DueAccountDeletions :many
SELECT account_id FROM account_deletions
WHERE due_at <= @at::timestamptz AND cancelled_at IS NULL AND completed_at IS NULL ORDER BY due_at LIMIT 200;

-- name: SuppressAccount :exec
UPDATE accounts SET
    status = 'deleted', first_names = 'Cuenta eliminada', last_names = '', document_type = NULL, document_number = NULL,
    validating_tenant_id = NULL, email = NULL, login_email = NULL, mobile = NULL, adult_declared_at = NULL, password_hash = repeat('-', 60),
    updated_at = now()
WHERE id = @id;

-- name: SuppressSessions :exec
-- Las filas quedan para los indicadores de cada empresa (cuántos ingresos hubo), sin nada que diga de quién ni desde dónde.
UPDATE sessions SET ended_at = coalesce(ended_at, now()), end_reason = coalesce(end_reason, 'account_deleted'), device_id = NULL, ip = NULL,
    user_agent = NULL
WHERE account_id = @account_id;

-- name: SuppressChallenges :exec
-- document_key es un resumen de un número corto: se puede adivinar probando. Se cambia por uno al azar.
UPDATE otp_challenges SET document_key = sha256(gen_random_uuid()::text::bytea), document_type = NULL, document_number = NULL, person_public_id = NULL,
    contact_value = NULL, contact_field = NULL, destination_hash = NULL, ip = NULL
WHERE account_id = @account_id OR requester_account_id = @account_id OR document_key = ANY(@document_keys::bytea[]);

-- name: DeleteCeremonies :exec
DELETE FROM webauthn_ceremonies WHERE account_id = @account_id;

-- name: DeleteDevices :exec
DELETE FROM devices WHERE account_id = @account_id;

-- name: DeletePushSubscriptions :exec
DELETE FROM push_subscriptions WHERE account_id = @account_id;

-- name: DeleteNotificationPreferences :exec
DELETE FROM notification_preferences WHERE account_id = @account_id;

-- name: DeleteFinRecurrences :exec
DELETE FROM fin_recurrences WHERE account_id = @account_id;

-- name: DeleteFinBudgets :exec
DELETE FROM fin_budgets WHERE account_id = @account_id;

-- name: DeleteFinEntries :execrows
DELETE FROM fin_entries WHERE account_id = @account_id;

-- name: DeleteFinCategories :exec
DELETE FROM fin_categories WHERE account_id = @account_id;

-- name: DeleteFinAccounts :exec
DELETE FROM fin_accounts WHERE account_id = @account_id;

-- name: ForgetChallengeContacts :execrows
-- El correo o celular de un código sólo se necesita mientras el código vive: el de quien empezó un registro y no lo terminó no se guarda.
UPDATE otp_challenges SET contact_value = NULL WHERE contact_value IS NOT NULL AND created_at < @before::timestamptz;

-- name: ForgetOldChallenges :execrows
-- La fila queda para contar los mensajes que se cobran a cada entidad; de quién era y desde dónde, no. Una ya olvidada no se reescribe.
UPDATE otp_challenges SET document_key = sha256(gen_random_uuid()::text::bytea), ip = NULL, document_type = NULL, document_number = NULL,
    person_public_id = NULL, contact_value = NULL, destination_hash = NULL
WHERE created_at < @before::timestamptz AND (ip IS NOT NULL OR destination_hash IS NOT NULL OR document_number IS NOT NULL);

-- name: ForgetOldThrottles :execrows
-- Un intento fallido sólo cuenta por unos minutos.
DELETE FROM login_throttle WHERE updated_at < @before::timestamptz AND (locked_until IS NULL OR locked_until < @before::timestamptz);
