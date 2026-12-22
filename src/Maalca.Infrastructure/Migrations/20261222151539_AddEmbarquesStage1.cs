using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddEmbarquesStage1 : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<Guid>(
                name: "CustomerId",
                table: "RouteStops",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<Guid>(
                name: "PickupRequestId",
                table: "RouteStops",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "CustomerId",
                table: "Payments",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<bool>(
                name: "AcceptsPublicRequests",
                table: "DeliveryRoutes",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.AddColumn<Guid>(
                name: "PickupZoneId",
                table: "DeliveryRoutes",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PublicCode",
                table: "DeliveryRoutes",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "WindowEnd",
                table: "DeliveryRoutes",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<TimeOnly>(
                name: "WindowStart",
                table: "DeliveryRoutes",
                type: "time without time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "CargoRateId",
                table: "DeliveryItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "PickupRequestLineId",
                table: "DeliveryItems",
                type: "uuid",
                nullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "CustomerId",
                table: "Deliveries",
                type: "uuid",
                nullable: true,
                oldClrType: typeof(Guid),
                oldType: "uuid");

            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "Deliveries",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "ServiceZones",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Purpose = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ServiceZones", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ServiceZones_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "CargoRates",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Name = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    NameEn = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: true),
                    Unit = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    RegisteredPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    DestinationZoneId = table.Column<Guid>(type: "uuid", nullable: true),
                    PromoNote = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    PromoNoteEn = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    IsActive = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CargoRates", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CargoRates_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CargoRates_ServiceZones_DestinationZoneId",
                        column: x => x.DestinationZoneId,
                        principalTable: "ServiceZones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "PickupRequests",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Code = table.Column<int>(type: "integer", nullable: false),
                    Channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    DeliveryRouteId = table.Column<Guid>(type: "uuid", nullable: true),
                    PickupZoneId = table.Column<Guid>(type: "uuid", nullable: true),
                    PreferredDate = table.Column<DateOnly>(type: "date", nullable: true),
                    WindowStart = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    WindowEnd = table.Column<TimeOnly>(type: "time without time zone", nullable: true),
                    SenderName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    SenderPhone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    SenderEmail = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    SenderAddress = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    RecipientName = table.Column<string>(type: "character varying(120)", maxLength: 120, nullable: false),
                    RecipientPhone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    RecipientIdNumber = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    DestinationZoneId = table.Column<Guid>(type: "uuid", nullable: true),
                    EstimatedTotal = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    PhotoPath = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    CustomerId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedByMapId = table.Column<Guid>(type: "uuid", nullable: true),
                    ClaimTokenHash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    ClaimedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    IdempotencyKey = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PickupRequests", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PickupRequests_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_PickupRequests_Customers_CustomerId",
                        column: x => x.CustomerId,
                        principalTable: "Customers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PickupRequests_DeliveryRoutes_DeliveryRouteId",
                        column: x => x.DeliveryRouteId,
                        principalTable: "DeliveryRoutes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_PickupRequests_ServiceZones_DestinationZoneId",
                        column: x => x.DestinationZoneId,
                        principalTable: "ServiceZones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PickupRequests_ServiceZones_PickupZoneId",
                        column: x => x.PickupZoneId,
                        principalTable: "ServiceZones",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PickupRequests_UserAffiliateMaps_CreatedByMapId",
                        column: x => x.CreatedByMapId,
                        principalTable: "UserAffiliateMaps",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "PickupRequestLines",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    PickupRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    CargoRateId = table.Column<Guid>(type: "uuid", nullable: true),
                    Description = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    DeclaredQty = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    EstimatedUnitPrice = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PickupRequestLines", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PickupRequestLines_CargoRates_CargoRateId",
                        column: x => x.CargoRateId,
                        principalTable: "CargoRates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_PickupRequestLines_PickupRequests_PickupRequestId",
                        column: x => x.PickupRequestId,
                        principalTable: "PickupRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "ShipmentPieces",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    PickupRequestId = table.Column<Guid>(type: "uuid", nullable: false),
                    DeliveryItemId = table.Column<Guid>(type: "uuid", nullable: false),
                    Seq = table.Column<int>(type: "integer", nullable: false),
                    Code = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    Status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ShipmentPieces", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ShipmentPieces_DeliveryItems_DeliveryItemId",
                        column: x => x.DeliveryItemId,
                        principalTable: "DeliveryItems",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_ShipmentPieces_PickupRequests_PickupRequestId",
                        column: x => x.PickupRequestId,
                        principalTable: "PickupRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "TrackingLinks",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    AffiliateId = table.Column<Guid>(type: "uuid", nullable: false),
                    Token = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    PickupRequestId = table.Column<Guid>(type: "uuid", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TrackingLinks", x => x.Id);
                    table.CheckConstraint("CK_TrackingLink_OneSubject", "num_nonnulls(\"PickupRequestId\") = 1");
                    table.ForeignKey(
                        name: "FK_TrackingLinks_Affiliates_AffiliateId",
                        column: x => x.AffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_TrackingLinks_PickupRequests_PickupRequestId",
                        column: x => x.PickupRequestId,
                        principalTable: "PickupRequests",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NotificationSubscriptions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    TrackingLinkId = table.Column<Guid>(type: "uuid", nullable: false),
                    Channel = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Endpoint = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    P256dh = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    Auth = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    Email = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    Phone = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: true),
                    Lang = table.Column<string>(type: "character varying(5)", maxLength: 5, nullable: false),
                    RevokedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationSubscriptions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotificationSubscriptions_TrackingLinks_TrackingLinkId",
                        column: x => x.TrackingLinkId,
                        principalTable: "TrackingLinks",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "NotificationDeliveries",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    SubscriptionId = table.Column<Guid>(type: "uuid", nullable: false),
                    EventKind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    RouteStopId = table.Column<Guid>(type: "uuid", nullable: true),
                    SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    Error = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NotificationDeliveries", x => x.Id);
                    table.ForeignKey(
                        name: "FK_NotificationDeliveries_NotificationSubscriptions_Subscripti~",
                        column: x => x.SubscriptionId,
                        principalTable: "NotificationSubscriptions",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_NotificationDeliveries_RouteStops_RouteStopId",
                        column: x => x.RouteStopId,
                        principalTable: "RouteStops",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_RouteStops_PickupRequestId",
                table: "RouteStops",
                column: "PickupRequestId");

            migrationBuilder.AddCheckConstraint(
                name: "CK_RouteStop_KindSubject",
                table: "RouteStops",
                sql: "(\"Kind\" = 'delivery' AND \"CustomerId\" IS NOT NULL AND \"PickupRequestId\" IS NULL) OR (\"Kind\" = 'pickup' AND \"PickupRequestId\" IS NOT NULL AND \"CustomerId\" IS NULL)");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryRoutes_AffiliateId_PublicCode",
                table: "DeliveryRoutes",
                columns: new[] { "AffiliateId", "PublicCode" },
                unique: true,
                filter: "\"PublicCode\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryRoutes_PickupZoneId",
                table: "DeliveryRoutes",
                column: "PickupZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryItems_CargoRateId",
                table: "DeliveryItems",
                column: "CargoRateId");

            migrationBuilder.CreateIndex(
                name: "IX_DeliveryItems_PickupRequestLineId",
                table: "DeliveryItems",
                column: "PickupRequestLineId");

            migrationBuilder.CreateIndex(
                name: "IX_CargoRates_AffiliateId_SortOrder",
                table: "CargoRates",
                columns: new[] { "AffiliateId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_CargoRates_DestinationZoneId",
                table: "CargoRates",
                column: "DestinationZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveries_RouteStopId",
                table: "NotificationDeliveries",
                column: "RouteStopId");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationDeliveries_SubscriptionId_EventKind_RouteStopId",
                table: "NotificationDeliveries",
                columns: new[] { "SubscriptionId", "EventKind", "RouteStopId" },
                unique: true)
                .Annotation("Npgsql:NullsDistinct", false);

            migrationBuilder.CreateIndex(
                name: "IX_NotificationSubscriptions_TrackingLinkId_Email",
                table: "NotificationSubscriptions",
                columns: new[] { "TrackingLinkId", "Email" },
                unique: true,
                filter: "\"Email\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_NotificationSubscriptions_TrackingLinkId_Endpoint",
                table: "NotificationSubscriptions",
                columns: new[] { "TrackingLinkId", "Endpoint" },
                unique: true,
                filter: "\"Endpoint\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequestLines_CargoRateId",
                table: "PickupRequestLines",
                column: "CargoRateId");

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequestLines_PickupRequestId_SortOrder",
                table: "PickupRequestLines",
                columns: new[] { "PickupRequestId", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequests_AffiliateId_Code",
                table: "PickupRequests",
                columns: new[] { "AffiliateId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequests_AffiliateId_IdempotencyKey",
                table: "PickupRequests",
                columns: new[] { "AffiliateId", "IdempotencyKey" },
                unique: true,
                filter: "\"IdempotencyKey\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequests_AffiliateId_Status_CreatedAt",
                table: "PickupRequests",
                columns: new[] { "AffiliateId", "Status", "CreatedAt" });

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequests_ClaimTokenHash",
                table: "PickupRequests",
                column: "ClaimTokenHash",
                unique: true,
                filter: "\"ClaimTokenHash\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequests_CreatedByMapId",
                table: "PickupRequests",
                column: "CreatedByMapId");

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequests_CustomerId",
                table: "PickupRequests",
                column: "CustomerId");

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequests_DeliveryRouteId",
                table: "PickupRequests",
                column: "DeliveryRouteId");

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequests_DestinationZoneId",
                table: "PickupRequests",
                column: "DestinationZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_PickupRequests_PickupZoneId",
                table: "PickupRequests",
                column: "PickupZoneId");

            migrationBuilder.CreateIndex(
                name: "IX_ServiceZones_AffiliateId_Purpose_SortOrder",
                table: "ServiceZones",
                columns: new[] { "AffiliateId", "Purpose", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentPieces_AffiliateId_Code",
                table: "ShipmentPieces",
                columns: new[] { "AffiliateId", "Code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentPieces_DeliveryItemId",
                table: "ShipmentPieces",
                column: "DeliveryItemId");

            migrationBuilder.CreateIndex(
                name: "IX_ShipmentPieces_PickupRequestId",
                table: "ShipmentPieces",
                column: "PickupRequestId");

            migrationBuilder.CreateIndex(
                name: "IX_TrackingLinks_AffiliateId",
                table: "TrackingLinks",
                column: "AffiliateId");

            migrationBuilder.CreateIndex(
                name: "IX_TrackingLinks_PickupRequestId",
                table: "TrackingLinks",
                column: "PickupRequestId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_TrackingLinks_Token",
                table: "TrackingLinks",
                column: "Token",
                unique: true);

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryItems_CargoRates_CargoRateId",
                table: "DeliveryItems",
                column: "CargoRateId",
                principalTable: "CargoRates",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryItems_PickupRequestLines_PickupRequestLineId",
                table: "DeliveryItems",
                column: "PickupRequestLineId",
                principalTable: "PickupRequestLines",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_DeliveryRoutes_ServiceZones_PickupZoneId",
                table: "DeliveryRoutes",
                column: "PickupZoneId",
                principalTable: "ServiceZones",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);

            migrationBuilder.AddForeignKey(
                name: "FK_RouteStops_PickupRequests_PickupRequestId",
                table: "RouteStops",
                column: "PickupRequestId",
                principalTable: "PickupRequests",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryItems_CargoRates_CargoRateId",
                table: "DeliveryItems");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryItems_PickupRequestLines_PickupRequestLineId",
                table: "DeliveryItems");

            migrationBuilder.DropForeignKey(
                name: "FK_DeliveryRoutes_ServiceZones_PickupZoneId",
                table: "DeliveryRoutes");

            migrationBuilder.DropForeignKey(
                name: "FK_RouteStops_PickupRequests_PickupRequestId",
                table: "RouteStops");

            migrationBuilder.DropTable(
                name: "NotificationDeliveries");

            migrationBuilder.DropTable(
                name: "PickupRequestLines");

            migrationBuilder.DropTable(
                name: "ShipmentPieces");

            migrationBuilder.DropTable(
                name: "NotificationSubscriptions");

            migrationBuilder.DropTable(
                name: "CargoRates");

            migrationBuilder.DropTable(
                name: "TrackingLinks");

            migrationBuilder.DropTable(
                name: "PickupRequests");

            migrationBuilder.DropTable(
                name: "ServiceZones");

            migrationBuilder.DropIndex(
                name: "IX_RouteStops_PickupRequestId",
                table: "RouteStops");

            migrationBuilder.DropCheckConstraint(
                name: "CK_RouteStop_KindSubject",
                table: "RouteStops");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryRoutes_AffiliateId_PublicCode",
                table: "DeliveryRoutes");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryRoutes_PickupZoneId",
                table: "DeliveryRoutes");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryItems_CargoRateId",
                table: "DeliveryItems");

            migrationBuilder.DropIndex(
                name: "IX_DeliveryItems_PickupRequestLineId",
                table: "DeliveryItems");

            migrationBuilder.DropColumn(
                name: "PickupRequestId",
                table: "RouteStops");

            migrationBuilder.DropColumn(
                name: "AcceptsPublicRequests",
                table: "DeliveryRoutes");

            migrationBuilder.DropColumn(
                name: "PickupZoneId",
                table: "DeliveryRoutes");

            migrationBuilder.DropColumn(
                name: "PublicCode",
                table: "DeliveryRoutes");

            migrationBuilder.DropColumn(
                name: "WindowEnd",
                table: "DeliveryRoutes");

            migrationBuilder.DropColumn(
                name: "WindowStart",
                table: "DeliveryRoutes");

            migrationBuilder.DropColumn(
                name: "CargoRateId",
                table: "DeliveryItems");

            migrationBuilder.DropColumn(
                name: "PickupRequestLineId",
                table: "DeliveryItems");

            migrationBuilder.DropColumn(
                name: "PaymentMethod",
                table: "Deliveries");

            migrationBuilder.AlterColumn<Guid>(
                name: "CustomerId",
                table: "RouteStops",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "CustomerId",
                table: "Payments",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);

            migrationBuilder.AlterColumn<Guid>(
                name: "CustomerId",
                table: "Deliveries",
                type: "uuid",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"),
                oldClrType: typeof(Guid),
                oldType: "uuid",
                oldNullable: true);
        }
    }
}
