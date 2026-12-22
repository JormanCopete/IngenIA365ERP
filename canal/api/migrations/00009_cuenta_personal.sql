-- Cuenta personal (feature 039, M2; data-model.md «M2 · Cuenta»; research R10 a R15): se entra con documento o con correo, la zona personal
-- puede quedar abierta en un equipo, dos cuentas de la misma persona se unen y una cuenta se elimina de verdad.

-- +goose Up
ALTER TABLE accounts
    ALTER COLUMN document_type DROP NOT NULL,
    ALTER COLUMN document_number DROP NOT NULL,
    ALTER COLUMN validating_tenant_id DROP NOT NULL,
    -- El correo con que se ingresa: confirmado con un código y de una sola cuenta. El de contacto (email) puede repetirse.
    ADD COLUMN login_email       text CHECK (login_email = lower(login_email) AND length(login_email) <= 254),
    -- Cuándo dijo ser mayor de edad; hace falta para usar la zona personal.
    ADD COLUMN adult_declared_at timestamptz,
    ADD COLUMN merged_into       uuid REFERENCES accounts (id);

ALTER TABLE accounts DROP CONSTRAINT accounts_status_check;
ALTER TABLE accounts
    ADD CONSTRAINT accounts_status_check CHECK (status IN ('active', 'locked', 'deleting', 'deleted', 'merged')),
    ADD CONSTRAINT ck_accounts_documento CHECK (
        (document_type IS NULL) = (document_number IS NULL) AND (document_type IS NULL) = (validating_tenant_id IS NULL)),
    -- Una cuenta viva tiene con qué ingresar.
    ADD CONSTRAINT ck_accounts_ingreso CHECK (status IN ('deleted', 'merged') OR document_type IS NOT NULL OR login_email IS NOT NULL),
    -- Una suprimida no conserva nada de la persona (constitución, «Sistemas satélite», regla 6).
    ADD CONSTRAINT ck_accounts_suprimida CHECK (status NOT IN ('deleted', 'merged') OR (
        document_type IS NULL AND login_email IS NULL AND email IS NULL AND mobile IS NULL AND last_names = '')),
    -- El correo de ingreso es siempre el de contacto: el código de recuperación llega a donde la persona escribió.
    ADD CONSTRAINT ck_accounts_correo CHECK (login_email IS NULL OR login_email = lower(email)),
    ADD CONSTRAINT ck_accounts_unida CHECK ((status = 'merged') = (merged_into IS NOT NULL));

CREATE UNIQUE INDEX uk_accounts_login_email ON accounts (login_email) WHERE login_email IS NOT NULL;

-- Los correos de hoy ya pasaron por un código. Sirven para ingresar si no son de dos cuentas (una pareja con un solo correo).
UPDATE accounts a SET login_email = lower(a.email)
WHERE a.email IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM accounts b WHERE b.id <> a.id AND lower(b.email) = lower(a.email));

-- La persona pidió dejar abierta la zona personal en este equipo de confianza.
ALTER TABLE devices ADD COLUMN keep_personal boolean NOT NULL DEFAULT false;

-- Una sesión, dos niveles: al vencer la completa baja a personal (reduced_at) y no vuelve a subir; sin personal_expires_at termina, como antes.
-- tenant_id queda como la última empresa que usó (indicadores y orden del selector): una sesión reducida no la abre.
ALTER TABLE sessions
    ADD COLUMN personal_expires_at timestamptz,
    ADD COLUMN reduced_at          timestamptz,
    ADD CONSTRAINT ck_sessions_personal CHECK (personal_expires_at IS NULL OR personal_expires_at <= created_at + interval '90 days');
ALTER TABLE sessions DROP CONSTRAINT sessions_end_reason_check;
ALTER TABLE sessions ADD CONSTRAINT sessions_end_reason_check
    CHECK (end_reason IN ('logout', 'inactivity', 'expired', 'revoked', 'password_changed', 'unlocked', 'account_deleted', 'merged'));

ALTER TABLE otp_challenges
    -- Quién pide unir: la cuenta de la sesión. El código va a la otra (account_id).
    ADD COLUMN requester_account_id uuid REFERENCES accounts (id);
ALTER TABLE otp_challenges DROP CONSTRAINT otp_challenges_purpose_check;
ALTER TABLE otp_challenges ADD CONSTRAINT otp_challenges_purpose_check
    CHECK (purpose IN ('activation', 'new_device', 'recovery', 'contact_change', 'payment', 'register', 'link_document', 'merge'));

-- tenant_id nulo = un texto de la plataforma (IngenIA365), que responde por los datos de la zona personal.
ALTER TABLE legal_acceptances ALTER COLUMN tenant_id DROP NOT NULL;
ALTER TABLE legal_acceptances ADD CONSTRAINT ck_legal_acceptances_plataforma CHECK (tenant_id IS NOT NULL OR kind IN ('Terms', 'DataPolicy'));

-- La versión vigente de cada texto de la plataforma: espejo de lo que publica el ERP.
CREATE TABLE platform_legal_texts (
    kind          text        PRIMARY KEY CHECK (kind IN ('Terms', 'DataPolicy')),
    version       integer     NOT NULL CHECK (version > 0),
    content       text        NOT NULL CHECK (length(content) BETWEEN 1 AND 60000),
    published_at  timestamptz NOT NULL,
    updated_at    timestamptz NOT NULL DEFAULT now()
);

-- Quien pide eliminar su cuenta tiene hasta due_at para recuperarla; después se suprime.
CREATE TABLE account_deletions (
    id            uuid        PRIMARY KEY,
    account_id    uuid        NOT NULL REFERENCES accounts (id),
    requested_at  timestamptz NOT NULL,
    due_at        timestamptz NOT NULL,
    cancelled_at  timestamptz,
    completed_at  timestamptz,
    CONSTRAINT ck_account_deletions_plazo CHECK (due_at > requested_at AND due_at <= requested_at + interval '30 days'),
    CONSTRAINT ck_account_deletions_final CHECK (cancelled_at IS NULL OR completed_at IS NULL)
);

CREATE UNIQUE INDEX uk_account_deletions_abierta ON account_deletions (account_id) WHERE cancelled_at IS NULL AND completed_at IS NULL;
CREATE INDEX ix_account_deletions_por_vencer ON account_deletions (due_at) WHERE cancelled_at IS NULL AND completed_at IS NULL;

ALTER TABLE notification_preferences DROP CONSTRAINT notification_preferences_kind_check;
ALTER TABLE notification_preferences ADD CONSTRAINT notification_preferences_kind_check
    CHECK (kind IN ('due_reminder', 'payment_applied', 'payment_rejected', 'pending_resolved', 'budget_alert', 'recurrence_due'));

-- +goose Down
-- Sólo se devuelve si nadie usó lo nuevo: una cuenta sin documento o suprimida no cabe en el esquema anterior.
-- +goose StatementBegin
DO $$
BEGIN
    IF EXISTS (SELECT 1 FROM accounts WHERE document_type IS NULL OR status NOT IN ('active', 'locked'))
       OR EXISTS (SELECT 1 FROM legal_acceptances WHERE tenant_id IS NULL) THEN
        RAISE EXCEPTION 'Ya hay cuentas personales o eliminadas: esta migración no se devuelve sin perderlas.';
    END IF;
END;
$$;
-- +goose StatementEnd
DELETE FROM notification_preferences WHERE kind IN ('budget_alert', 'recurrence_due');
ALTER TABLE notification_preferences DROP CONSTRAINT notification_preferences_kind_check;
ALTER TABLE notification_preferences ADD CONSTRAINT notification_preferences_kind_check
    CHECK (kind IN ('due_reminder', 'payment_applied', 'payment_rejected', 'pending_resolved'));
DROP TABLE account_deletions;
DROP TABLE platform_legal_texts;
ALTER TABLE legal_acceptances DROP CONSTRAINT ck_legal_acceptances_plataforma;
ALTER TABLE legal_acceptances ALTER COLUMN tenant_id SET NOT NULL;
DELETE FROM otp_challenges WHERE purpose IN ('register', 'link_document', 'merge');
ALTER TABLE otp_challenges DROP CONSTRAINT otp_challenges_purpose_check;
ALTER TABLE otp_challenges ADD CONSTRAINT otp_challenges_purpose_check
    CHECK (purpose IN ('activation', 'new_device', 'recovery', 'contact_change', 'payment'));
ALTER TABLE otp_challenges DROP COLUMN requester_account_id;
UPDATE sessions SET end_reason = 'revoked' WHERE end_reason IN ('unlocked', 'account_deleted', 'merged');
ALTER TABLE sessions DROP CONSTRAINT sessions_end_reason_check;
ALTER TABLE sessions ADD CONSTRAINT sessions_end_reason_check
    CHECK (end_reason IN ('logout', 'inactivity', 'expired', 'revoked', 'password_changed'));
ALTER TABLE sessions DROP CONSTRAINT ck_sessions_personal, DROP COLUMN reduced_at, DROP COLUMN personal_expires_at;
ALTER TABLE devices DROP COLUMN keep_personal;
DROP INDEX uk_accounts_login_email;
ALTER TABLE accounts
    DROP CONSTRAINT ck_accounts_unida, DROP CONSTRAINT ck_accounts_correo, DROP CONSTRAINT ck_accounts_suprimida, DROP CONSTRAINT ck_accounts_ingreso, DROP CONSTRAINT ck_accounts_documento,
    DROP CONSTRAINT accounts_status_check,
    DROP COLUMN merged_into, DROP COLUMN adult_declared_at, DROP COLUMN login_email,
    ALTER COLUMN document_type SET NOT NULL, ALTER COLUMN document_number SET NOT NULL, ALTER COLUMN validating_tenant_id SET NOT NULL;
ALTER TABLE accounts ADD CONSTRAINT accounts_status_check CHECK (status IN ('active', 'locked'));
