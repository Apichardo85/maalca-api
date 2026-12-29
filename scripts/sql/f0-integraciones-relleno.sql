-- F0 · Capa de integraciones: relleno de datos (correr DESPUÉS de que la migración AddIntegrationLayer esté aplicada).
-- Staging primero, luego producción. Termina en ROLLBACK: revisa los SELECT del final y, si cuadran, cambia la última
-- línea a COMMIT y córrelo otra vez. Es idempotente: correrlo dos veces no duplica nada.
--
-- Qué hace:
--   1. Pone ProviderId (FK al catálogo) en las conexiones viejas de Clover y Facebook, que solo tenían el texto Provider.
--   2. Crea una conexión de United Bridge por cada CarrierAccount con llave, copiando la llave cifrada tal cual (mismo
--      secreto Jwt:Key en CloverService y CarrierService, así que no hay que descifrar nada).
--   3. Enlaza cada CarrierAccount con su conexión por FK.
-- No borra ni cambia la llave vieja (CarrierAccounts.ApiKeyEnc): se quita en un despliegue aparte.

BEGIN;

-- 1. FK al catálogo en las conexiones existentes.
UPDATE "IntegrationConnections" SET "ProviderId" = '6f0a1c2e-0001-4c1e-9a10-000000000001', "UpdatedAt" = now()
WHERE "ProviderId" IS NULL AND "Provider" = 'clover';

UPDATE "IntegrationConnections" SET "ProviderId" = '6f0a1c2e-0003-4c1e-9a10-000000000003', "UpdatedAt" = now()
WHERE "ProviderId" IS NULL AND "Provider" = 'facebook';

-- 2. Una conexión de United Bridge por negocio con llave guardada, si no existe ya.
INSERT INTO "IntegrationConnections"
    ("Id", "AffiliateId", "ProviderId", "Capabilities", "Provider", "Kind", "CredentialsEnc", "CredentialsLast4",
     "Status", "IsActive", "CreatedAt")
SELECT gen_random_uuid(), ca."AffiliateId", '6f0a1c2e-0002-4c1e-9a10-000000000002', 0, 'unitedbridge', 'carrier',
       ca."ApiKeyEnc", ca."ApiKeyLast4", 'connected', ca."IsActive", now()
FROM "CarrierAccounts" ca
WHERE ca."Provider" = 'unitedbridge'
  AND ca."ApiKeyEnc" IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM "IntegrationConnections" ic
                  WHERE ic."AffiliateId" = ca."AffiliateId" AND ic."Provider" = 'unitedbridge');

-- 3. Enlace llave con llave de la cuenta a su conexión.
UPDATE "CarrierAccounts" ca SET "ConnectionId" = ic."Id", "UpdatedAt" = now()
FROM "IntegrationConnections" ic
WHERE ca."ConnectionId" IS NULL
  AND ca."Provider" = 'unitedbridge'
  AND ic."AffiliateId" = ca."AffiliateId"
  AND ic."ProviderId" = '6f0a1c2e-0002-4c1e-9a10-000000000002';

-- Verificación: las tres cuentas deben dar 0.
SELECT 'conexiones sin ProviderId' AS chequeo, count(*) AS filas
FROM "IntegrationConnections" WHERE "ProviderId" IS NULL
UNION ALL
SELECT 'cuentas UB con llave sin conexión', count(*)
FROM "CarrierAccounts" WHERE "Provider" = 'unitedbridge' AND "ApiKeyEnc" IS NOT NULL AND "ConnectionId" IS NULL
UNION ALL
SELECT 'llaves UB distintas entre cuenta y conexión', count(*)
FROM "CarrierAccounts" ca JOIN "IntegrationConnections" ic ON ic."Id" = ca."ConnectionId"
WHERE ca."ApiKeyEnc" IS DISTINCT FROM ic."CredentialsEnc";

-- Detalle por negocio (sin llaves).
SELECT ic."AffiliateId", ip."Key" AS proveedor, ic."Status", ic."CredentialsLast4", ic."IsActive"
FROM "IntegrationConnections" ic JOIN "IntegrationProviders" ip ON ip."Id" = ic."ProviderId"
ORDER BY ic."AffiliateId", ip."SortOrder";

ROLLBACK;
