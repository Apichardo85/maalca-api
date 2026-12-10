-- Backfill de StoreCustomers.CustomerId (cuenta de tienda ↔ cliente del CRM por llave).
-- NO lo corre la migración: se revisa y se corre a mano después de desplegar 20261210230000_AddQuoteModeAndFiscalProvider.
-- Sin este backfill nada se rompe: el código enlaza la llave la primera vez que la necesita (pedido, cotización,
-- aprobación). El backfill solo adelanta ese enlace para las cuentas que ya existen.
--
-- Regla: solo se enlaza cuando en ese negocio hay EXACTAMENTE un cliente con ese correo (sin ambigüedad).
-- Idempotente: solo toca filas con CustomerId NULL.

-- 1) Vista previa: cuántas cuentas se enlazarían y cuántas quedan ambiguas o sin cliente.
WITH matches AS (
    SELECT sc."Id" AS "StoreCustomerId", COUNT(c."Id") AS n, MIN(c."Id"::text)::uuid AS "CustomerId"
    FROM "StoreCustomers" sc
    LEFT JOIN "Customers" c
      ON c."AffiliateId" = sc."AffiliateId"
     AND c."Email" IS NOT NULL
     AND lower(trim(c."Email")) = lower(trim(sc."Email"))
    WHERE sc."CustomerId" IS NULL
    GROUP BY sc."Id"
)
SELECT
    COUNT(*) FILTER (WHERE n = 1) AS se_enlazan,
    COUNT(*) FILTER (WHERE n > 1) AS ambiguas,
    COUNT(*) FILTER (WHERE n = 0) AS sin_cliente
FROM matches;

-- 2) Enlace (correr solo después de revisar la vista previa).
-- BEGIN;
-- WITH matches AS (
--     SELECT sc."Id" AS "StoreCustomerId", COUNT(c."Id") AS n, MIN(c."Id"::text)::uuid AS "CustomerId"
--     FROM "StoreCustomers" sc
--     JOIN "Customers" c
--       ON c."AffiliateId" = sc."AffiliateId"
--      AND c."Email" IS NOT NULL
--      AND lower(trim(c."Email")) = lower(trim(sc."Email"))
--     WHERE sc."CustomerId" IS NULL
--     GROUP BY sc."Id"
-- )
-- UPDATE "StoreCustomers" sc
-- SET "CustomerId" = m."CustomerId", "UpdatedAt" = now()
-- FROM matches m
-- WHERE m."StoreCustomerId" = sc."Id" AND m.n = 1 AND sc."CustomerId" IS NULL;
-- -- Revisar el conteo de filas actualizadas contra "se_enlazan" de la vista previa, y entonces:
-- COMMIT;
