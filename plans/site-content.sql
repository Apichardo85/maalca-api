START TRANSACTION;
ALTER TABLE "Affiliates" ADD "IsPlatformDemo" boolean NOT NULL DEFAULT FALSE;

CREATE TABLE "PlatformFaqs" (
    "Id" uuid NOT NULL,
    "QuestionEs" character varying(300),
    "QuestionEn" character varying(300),
    "AnswerEs" character varying(2000),
    "AnswerEn" character varying(2000),
    "SortOrder" integer NOT NULL,
    "IsPublished" boolean NOT NULL,
    "UpdatedBy" character varying(255),
    "CreatedAt" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone,
    CONSTRAINT "PK_PlatformFaqs" PRIMARY KEY ("Id")
);

CREATE TABLE "PlatformMedia" (
    "Id" uuid NOT NULL,
    "Kind" character varying(20) NOT NULL,
    "Lang" character varying(2),
    "Url" character varying(1000),
    "YouTubeId" character varying(11),
    "PosterUrl" character varying(1000),
    "DurationSeconds" integer,
    "AltEs" character varying(300),
    "AltEn" character varying(300),
    "UpdatedBy" character varying(255),
    "CreatedAt" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone,
    CONSTRAINT "PK_PlatformMedia" PRIMARY KEY ("Id")
);

CREATE TABLE "PlatformSections" (
    "Id" uuid NOT NULL,
    "Section" character varying(30) NOT NULL,
    "IsVisible" boolean NOT NULL,
    "SortOrder" integer NOT NULL,
    "UpdatedBy" character varying(255),
    "CreatedAt" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone,
    CONSTRAINT "PK_PlatformSections" PRIMARY KEY ("Id")
);

CREATE TABLE "BusinessTypeShowcases" (
    "Id" uuid NOT NULL,
    "BusinessType" integer NOT NULL,
    "IsPublished" boolean NOT NULL,
    "SortOrder" integer NOT NULL,
    "TitleEs" character varying(160),
    "TitleEn" character varying(160),
    "SummaryEs" character varying(1200),
    "SummaryEn" character varying(1200),
    "VideoEsId" uuid,
    "VideoEnId" uuid,
    "DemoAffiliateId" uuid,
    "UpdatedBy" character varying(255),
    "CreatedAt" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone,
    CONSTRAINT "PK_BusinessTypeShowcases" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_BusinessTypeShowcases_Affiliates_DemoAffiliateId" FOREIGN KEY ("DemoAffiliateId") REFERENCES "Affiliates" ("Id") ON DELETE SET NULL,
    CONSTRAINT "FK_BusinessTypeShowcases_PlatformMedia_VideoEnId" FOREIGN KEY ("VideoEnId") REFERENCES "PlatformMedia" ("Id") ON DELETE SET NULL,
    CONSTRAINT "FK_BusinessTypeShowcases_PlatformMedia_VideoEsId" FOREIGN KEY ("VideoEsId") REFERENCES "PlatformMedia" ("Id") ON DELETE SET NULL
);

CREATE TABLE "PlatformFeatures" (
    "Id" uuid NOT NULL,
    "Group" character varying(20) NOT NULL,
    "IsPublished" boolean NOT NULL,
    "SortOrder" integer NOT NULL,
    "TitleEs" character varying(160),
    "TitleEn" character varying(160),
    "TextEs" character varying(1200),
    "TextEn" character varying(1200),
    "VisibleCountries" character varying(200),
    "MediaId" uuid,
    "UpdatedBy" character varying(255),
    "CreatedAt" timestamp with time zone NOT NULL,
    "UpdatedAt" timestamp with time zone,
    CONSTRAINT "PK_PlatformFeatures" PRIMARY KEY ("Id"),
    CONSTRAINT "FK_PlatformFeatures_PlatformMedia_MediaId" FOREIGN KEY ("MediaId") REFERENCES "PlatformMedia" ("Id") ON DELETE SET NULL
);

CREATE UNIQUE INDEX "IX_BusinessTypeShowcases_BusinessType" ON "BusinessTypeShowcases" ("BusinessType");

CREATE INDEX "IX_BusinessTypeShowcases_DemoAffiliateId" ON "BusinessTypeShowcases" ("DemoAffiliateId");

CREATE INDEX "IX_BusinessTypeShowcases_VideoEnId" ON "BusinessTypeShowcases" ("VideoEnId");

CREATE INDEX "IX_BusinessTypeShowcases_VideoEsId" ON "BusinessTypeShowcases" ("VideoEsId");

CREATE INDEX "IX_PlatformFeatures_Group_SortOrder" ON "PlatformFeatures" ("Group", "SortOrder");

CREATE INDEX "IX_PlatformFeatures_MediaId" ON "PlatformFeatures" ("MediaId");

CREATE UNIQUE INDEX "IX_PlatformSections_Section" ON "PlatformSections" ("Section");

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261230002409_AddPlatformSiteContent', '10.0.15');

COMMIT;

START TRANSACTION;
ALTER TABLE "BusinessTypeShowcases" ADD "FeaturedModules" character varying(500);

ALTER TABLE "BusinessTypeShowcases" ADD "SignupOpen" boolean NOT NULL DEFAULT FALSE;

UPDATE "BusinessTypeShowcases" SET "SignupOpen" = TRUE WHERE "BusinessType" IN (0, 1, 2, 3, 4, 7, 8);


UPDATE "BusinessTypeShowcases" SET "FeaturedModules" = CASE "BusinessType"
    WHEN 0 THEN 'orders,station,board,reservations,pos,inventory'
    WHEN 1 THEN 'appointments,queue,staff,board,invoices'
    WHEN 2 THEN 'appointments,proposals,invoices,catalog,staff'
    WHEN 3 THEN 'catalog,orders,inventory,pos,shipping'
    WHEN 8 THEN 'vehicles,page,proposals,invoices,staff'
END
WHERE "UpdatedBy" = 'contenido-inicial' AND "FeaturedModules" IS NULL AND "BusinessType" IN (0, 1, 2, 3, 8);
UPDATE "PlatformFeatures" SET "VisibleCountries" = 'DO'
WHERE "UpdatedBy" = 'contenido-inicial' AND "Group" = 'Pain' AND "TitleEs" = 'Facturar con comprobante fiscal es manual' AND "VisibleCountries" IS NULL;

INSERT INTO "__EFMigrationsHistory" ("MigrationId", "ProductVersion")
VALUES ('20261230011434_AddSignupOpenAndFeaturedModules', '10.0.15');

COMMIT;

