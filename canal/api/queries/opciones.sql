-- Zonas de la plataforma y logos (feature 039, M1): espejo de lo que publica el ERP.

-- name: UpsertPlatformOptions :exec
INSERT INTO platform_options (zone, options) VALUES (@zone, @options)
ON CONFLICT (zone) DO UPDATE SET options = EXCLUDED.options, updated_at = now()
WHERE platform_options.options IS DISTINCT FROM EXCLUDED.options;

-- name: GetPlatformOptions :one
SELECT options FROM platform_options WHERE zone = @zone;

-- name: LogoVersion :one
SELECT version FROM tenant_logos WHERE tenant_id = @tenant_id;

-- name: UpsertTenantLogo :exec
INSERT INTO tenant_logos (tenant_id, version, content_type, bytes) VALUES (@tenant_id, @version, @content_type, @bytes)
ON CONFLICT (tenant_id) DO UPDATE SET
    version = EXCLUDED.version, content_type = EXCLUDED.content_type, bytes = EXCLUDED.bytes, updated_at = now();

-- name: DeleteTenantLogo :exec
DELETE FROM tenant_logos WHERE tenant_id = @tenant_id;

-- name: GetTenantLogo :one
-- Sólo el de una empresa con el canal encendido.
SELECT l.version, l.content_type, l.bytes
FROM tenant_logos l
JOIN tenants t ON t.id = l.tenant_id
WHERE t.tenant_public_id = @tenant_public_id AND t.is_enabled;
