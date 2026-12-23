-- Opciones por empresa y zonas de la plataforma (feature 039, M1; FR-013 a FR-021; specs/039-…/data-model.md §3). Son un espejo de lo que
-- publica el ERP: aquí no se configura nada, sólo se muestra y se hace cumplir.

-- +goose Up

-- NULL = el ERP todavía no las manda (una versión anterior): se ofrecen las de siempre. Una lista vacía = la empresa apagó todo.
ALTER TABLE tenants
    ADD COLUMN options jsonb CHECK (options IS NULL OR jsonb_typeof(options) = 'array');

-- Los enlaces y páginas de la plataforma, por zona. Una sola fila por zona.
CREATE TABLE platform_options (
    zone        text        PRIMARY KEY CHECK (zone IN ('public', 'personal')),
    options     jsonb       NOT NULL CHECK (jsonb_typeof(options) = 'array'),
    updated_at  timestamptz NOT NULL DEFAULT now()
);

-- El logo de cada empresa: el mismo de sus impresos. Se guarda para no pedirlo al ERP en cada visita.
CREATE TABLE tenant_logos (
    tenant_id     uuid        PRIMARY KEY REFERENCES tenants (id),
    version       uuid        NOT NULL,
    content_type  text        NOT NULL CHECK (content_type IN ('image/png', 'image/jpeg')),
    bytes         bytea       NOT NULL CHECK (octet_length(bytes) BETWEEN 1 AND 1048576),
    updated_at    timestamptz NOT NULL DEFAULT now()
);

-- La última empresa que usó la persona sale primero (FR-006). Sin last_activity_at en el índice: cambia en cada petición.
CREATE INDEX ix_sessions_account_tenant ON sessions (account_id, tenant_id) WHERE tenant_id IS NOT NULL;

-- +goose Down
DROP TABLE tenant_logos;
DROP TABLE platform_options;
DROP INDEX ix_sessions_account_tenant;
ALTER TABLE tenants DROP COLUMN options;
