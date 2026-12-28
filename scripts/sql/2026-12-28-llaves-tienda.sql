-- Fase 3 del plan de arreglos (QA de Brechen, C8): relleno ÚNICO de llaves antes de retirar las lecturas por correo.
-- Desde maalca-api (fase 3) el código lee solo por llave:
--   - el portal del cliente y la ficha de Clientes usan StoreCustomers."CustomerId";
--   - "Mis pedidos" usa Orders."StoreCustomerId" (ya no enlaza por correo en cada lectura).
-- Este script rellena esas llaves una sola vez desde el correo, SOLO donde la coincidencia es única dentro del mismo
-- negocio. Lo ambiguo no se toca: se lista al final para enlazarlo a mano desde el panel.
--
-- Orden de despliegue: este SQL (COMMIT) → maalca-api → maalca-web. Idempotente: solo toca llaves en NULL.
-- Termina en ROLLBACK como ensayo. Para aplicar: revisa los conteos, cambia la última línea a COMMIT y córrelo completo.
-- Reversa: guarda la salida de los pasos 1 y 2 de la corrida con COMMIT. Esos "Id" son los únicos que cambian y se
-- pueden volver a NULL.

BEGIN;

-- 0) Vista previa: qué se enlazaría y qué queda ambiguo.
WITH sc_match AS (
    SELECT sc."Id", COUNT(c."Id") AS n
    FROM "StoreCustomers" sc
    LEFT JOIN "Customers" c
      ON c."AffiliateId" = sc."AffiliateId"
     AND c."EmailKey" = NULLIF(lower(btrim(sc."Email")), '')
    WHERE sc."CustomerId" IS NULL
    GROUP BY sc."Id"
),
ord_match AS (
    SELECT o."Id", COUNT(sc."Id") AS n
    FROM "Orders" o
    LEFT JOIN "StoreCustomers" sc
      ON sc."AffiliateId" = o."AffiliateId"
     AND lower(btrim(sc."Email")) = lower(btrim(o."CustomerEmail"))
    WHERE o."StoreCustomerId" IS NULL AND o."CustomerEmail" IS NOT NULL AND btrim(o."CustomerEmail") <> ''
    GROUP BY o."Id"
)
SELECT 'cuentas → ficha' AS que,
       COUNT(*) FILTER (WHERE n = 1) AS se_enlazan,
       COUNT(*) FILTER (WHERE n > 1) AS ambiguas,
       COUNT(*) FILTER (WHERE n = 0) AS sin_coincidencia
FROM sc_match
UNION ALL
SELECT 'pedidos → cuenta',
       COUNT(*) FILTER (WHERE n = 1),
       COUNT(*) FILTER (WHERE n > 1),
       COUNT(*) FILTER (WHERE n = 0)
FROM ord_match;

-- 1) Cuentas de tienda → ficha de Clientes (una sola ficha con ese correo en el negocio).
WITH m AS (
    SELECT sc."Id" AS sc_id, MIN(c."Id"::text)::uuid AS customer_id, COUNT(c."Id") AS n
    FROM "StoreCustomers" sc
    JOIN "Customers" c
      ON c."AffiliateId" = sc."AffiliateId"
     AND c."EmailKey" = NULLIF(lower(btrim(sc."Email")), '')
    WHERE sc."CustomerId" IS NULL
    GROUP BY sc."Id"
)
UPDATE "StoreCustomers" sc
SET "CustomerId" = m.customer_id, "UpdatedAt" = now()
FROM m
WHERE m.sc_id = sc."Id" AND m.n = 1 AND sc."CustomerId" IS NULL
RETURNING sc."Id" AS cuenta_enlazada, sc."CustomerId" AS ficha;

-- 2) Pedidos de invitado → cuenta de tienda (una sola cuenta con ese correo en el negocio).
WITH m AS (
    SELECT o."Id" AS order_id, MIN(sc."Id"::text)::uuid AS sc_id, COUNT(sc."Id") AS n
    FROM "Orders" o
    JOIN "StoreCustomers" sc
      ON sc."AffiliateId" = o."AffiliateId"
     AND lower(btrim(sc."Email")) = lower(btrim(o."CustomerEmail"))
    WHERE o."StoreCustomerId" IS NULL AND o."CustomerEmail" IS NOT NULL
    GROUP BY o."Id"
)
UPDATE "Orders" o
SET "StoreCustomerId" = m.sc_id
FROM m
WHERE m.order_id = o."Id" AND m.n = 1 AND o."StoreCustomerId" IS NULL
RETURNING o."Id" AS pedido_enlazado, o."StoreCustomerId" AS cuenta;

-- 3) Lo que quedó sin llave por ambigüedad: se enlaza a mano (Listas de precio > Miembros > Enlazar con cliente).
SELECT a."Slug", sc."Id" AS store_customer_id, sc."Email", sc."Status"
FROM "StoreCustomers" sc
JOIN "Affiliates" a ON a."Id" = sc."AffiliateId"
WHERE sc."CustomerId" IS NULL AND sc."Status" = 'approved'
ORDER BY a."Slug", sc."Email";

ROLLBACK;
