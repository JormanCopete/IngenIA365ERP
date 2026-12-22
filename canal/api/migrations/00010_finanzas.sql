-- Mis finanzas (feature 039, M2; data-model.md; research R16; constitución 2.2.0, «Sistemas satélite», reglas 4 y 6): lo que la persona anota de
-- su propio dinero. No es de ninguna empresa, no va al ERP y no se cruza con nada. Pesos enteros. Se borra cuando ella lo borra.
--
-- La llave es (account_id, id) y las relaciones llevan las dos columnas: nada puede apuntar a lo de otra persona, y un id ajeno ni choca ni se
-- descubre. Las relaciones se pueden diferir para pasar todo de una cuenta a otra al unirlas.

-- +goose Up
CREATE TABLE fin_accounts (
    account_id          uuid        NOT NULL REFERENCES accounts (id),
    id                  uuid        NOT NULL,
    name                text        NOT NULL CHECK (length(name) BETWEEN 1 AND 60),
    kind                text        NOT NULL CHECK (kind IN ('cash', 'bank', 'card', 'savings', 'other')),
    -- Puede ser negativo: lo que se debe en una tarjeta.
    opening_balance     bigint      NOT NULL DEFAULT 0 CHECK (opening_balance BETWEEN -999999999999 AND 999999999999),
    include_in_balance  boolean     NOT NULL DEFAULT true,
    is_default          boolean     NOT NULL DEFAULT false,
    archived_at         timestamptz,
    created_at          timestamptz NOT NULL,
    updated_at          timestamptz NOT NULL,
    PRIMARY KEY (account_id, id),
    CONSTRAINT ck_fin_accounts_predeterminada CHECK (NOT is_default OR archived_at IS NULL)
);

CREATE UNIQUE INDEX uk_fin_accounts_predeterminada ON fin_accounts (account_id) WHERE is_default;

CREATE TABLE fin_categories (
    account_id   uuid        NOT NULL REFERENCES accounts (id),
    id           uuid        NOT NULL,
    kind         text        NOT NULL CHECK (kind IN ('income', 'expense')),
    name         text        NOT NULL CHECK (length(name) BETWEEN 1 AND 40),
    icon         text        NOT NULL CHECK (length(icon) BETWEEN 1 AND 30),
    color        text        NOT NULL CHECK (length(color) BETWEEN 1 AND 20),
    -- El código de una inicial, para no crearla dos veces ni repetirla al unir cuentas.
    system_code  text        CHECK (length(system_code) <= 40),
    archived_at  timestamptz,
    created_at   timestamptz NOT NULL,
    updated_at   timestamptz NOT NULL,
    PRIMARY KEY (account_id, id)
);

CREATE UNIQUE INDEX uk_fin_categories_inicial ON fin_categories (account_id, system_code) WHERE system_code IS NOT NULL;

CREATE TABLE fin_entries (
    account_id      uuid        NOT NULL REFERENCES accounts (id),
    id              uuid        NOT NULL,
    kind            text        NOT NULL CHECK (kind IN ('income', 'expense', 'transfer')),
    amount          bigint      NOT NULL CHECK (amount BETWEEN 1 AND 999999999999),
    entry_date      date        NOT NULL CHECK (entry_date >= DATE '2000-01-01'),
    fin_account_id  uuid        NOT NULL,
    to_account_id   uuid,
    category_id     uuid,
    note            text        NOT NULL DEFAULT '' CHECK (length(note) <= 200),
    -- El recurrente que lo registró, si fue uno. Sin relación: quitar el recurrente no toca lo ya registrado.
    recurrence_id   uuid,
    created_at      timestamptz NOT NULL,
    updated_at      timestamptz NOT NULL,
    PRIMARY KEY (account_id, id),
    CONSTRAINT ck_fin_entries_forma CHECK (
        (kind = 'transfer' AND to_account_id IS NOT NULL AND to_account_id <> fin_account_id AND category_id IS NULL)
        OR (kind <> 'transfer' AND to_account_id IS NULL AND category_id IS NOT NULL)),
    CONSTRAINT fk_fin_entries_cuenta FOREIGN KEY (account_id, fin_account_id) REFERENCES fin_accounts (account_id, id) DEFERRABLE INITIALLY IMMEDIATE,
    CONSTRAINT fk_fin_entries_destino FOREIGN KEY (account_id, to_account_id) REFERENCES fin_accounts (account_id, id) DEFERRABLE INITIALLY IMMEDIATE,
    CONSTRAINT fk_fin_entries_categoria FOREIGN KEY (account_id, category_id) REFERENCES fin_categories (account_id, id) DEFERRABLE INITIALLY IMMEDIATE
);

CREATE INDEX ix_fin_entries_fecha ON fin_entries (account_id, entry_date DESC, created_at DESC, id DESC);
CREATE INDEX ix_fin_entries_cuenta ON fin_entries (account_id, fin_account_id);
CREATE INDEX ix_fin_entries_destino ON fin_entries (account_id, to_account_id) WHERE to_account_id IS NOT NULL;
CREATE INDEX ix_fin_entries_categoria ON fin_entries (account_id, category_id, entry_date) WHERE category_id IS NOT NULL;

CREATE TABLE fin_budgets (
    account_id     uuid        NOT NULL REFERENCES accounts (id),
    id             uuid        NOT NULL,
    -- Nula = el total de gastos.
    category_id    uuid,
    period         text        NOT NULL CHECK (period IN ('weekly', 'biweekly', 'monthly', 'yearly')),
    amount         bigint      NOT NULL CHECK (amount BETWEEN 1 AND 999999999999),
    alert_percent  integer     NOT NULL DEFAULT 80 CHECK (alert_percent BETWEEN 1 AND 100),
    created_at     timestamptz NOT NULL,
    updated_at     timestamptz NOT NULL,
    PRIMARY KEY (account_id, id),
    CONSTRAINT fk_fin_budgets_categoria FOREIGN KEY (account_id, category_id) REFERENCES fin_categories (account_id, id) DEFERRABLE INITIALLY IMMEDIATE
);

CREATE UNIQUE INDEX uk_fin_budgets_categoria ON fin_budgets (account_id, category_id, period) NULLS NOT DISTINCT;

-- Un aviso por presupuesto y período (FR-026): la llave lo garantiza.
CREATE TABLE fin_budget_alerts (
    account_id    uuid        NOT NULL,
    budget_id     uuid        NOT NULL,
    period_start  date        NOT NULL,
    created_at    timestamptz NOT NULL,
    PRIMARY KEY (account_id, budget_id, period_start),
    CONSTRAINT fk_fin_budget_alerts_presupuesto FOREIGN KEY (account_id, budget_id) REFERENCES fin_budgets (account_id, id)
        ON DELETE CASCADE DEFERRABLE INITIALLY IMMEDIATE
);

CREATE TABLE fin_recurrences (
    account_id      uuid        NOT NULL REFERENCES accounts (id),
    id              uuid        NOT NULL,
    kind            text        NOT NULL CHECK (kind IN ('income', 'expense', 'transfer')),
    amount          bigint      NOT NULL CHECK (amount BETWEEN 1 AND 999999999999),
    fin_account_id  uuid        NOT NULL,
    to_account_id   uuid,
    category_id     uuid,
    note            text        NOT NULL DEFAULT '' CHECK (length(note) <= 200),
    frequency       text        NOT NULL CHECK (frequency IN ('daily', 'weekly', 'biweekly', 'monthly', 'bimonthly', 'quarterly', 'semiannual', 'yearly')),
    mode            text        NOT NULL CHECK (mode IN ('auto', 'remind')),
    -- Cada fecha se calcula desde aquí, nunca desde la anterior: por eso el 31 vuelve a ser 31 después de un mes corto.
    starts_on       date        NOT NULL,
    ends_on         date,
    -- La próxima; nula cuando ya pasó la última.
    next_on         date,
    is_active       boolean     NOT NULL DEFAULT true,
    created_at      timestamptz NOT NULL,
    updated_at      timestamptz NOT NULL,
    PRIMARY KEY (account_id, id),
    CONSTRAINT ck_fin_recurrences_fechas CHECK (ends_on IS NULL OR ends_on >= starts_on),
    CONSTRAINT ck_fin_recurrences_forma CHECK (
        (kind = 'transfer' AND to_account_id IS NOT NULL AND to_account_id <> fin_account_id AND category_id IS NULL)
        OR (kind <> 'transfer' AND to_account_id IS NULL AND category_id IS NOT NULL)),
    CONSTRAINT fk_fin_recurrences_cuenta FOREIGN KEY (account_id, fin_account_id) REFERENCES fin_accounts (account_id, id) DEFERRABLE INITIALLY IMMEDIATE,
    CONSTRAINT fk_fin_recurrences_destino FOREIGN KEY (account_id, to_account_id) REFERENCES fin_accounts (account_id, id) DEFERRABLE INITIALLY IMMEDIATE,
    CONSTRAINT fk_fin_recurrences_categoria FOREIGN KEY (account_id, category_id) REFERENCES fin_categories (account_id, id) DEFERRABLE INITIALLY IMMEDIATE
);

CREATE INDEX ix_fin_recurrences_por_registrar ON fin_recurrences (next_on) WHERE is_active AND next_on IS NOT NULL;

-- +goose Down
DROP TABLE fin_recurrences;
DROP TABLE fin_budget_alerts;
DROP TABLE fin_budgets;
DROP TABLE fin_entries;
DROP TABLE fin_categories;
DROP TABLE fin_accounts;
