using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddPlatformSiteContent : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "IsPlatformDemo",
                table: "Affiliates",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.CreateTable(
                name: "PlatformFaqs",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    QuestionEs = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    QuestionEn = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    AnswerEs = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    AnswerEn = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    IsPublished = table.Column<bool>(type: "boolean", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformFaqs", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlatformMedia",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Kind = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    Lang = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    Url = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    YouTubeId = table.Column<string>(type: "character varying(11)", maxLength: 11, nullable: true),
                    PosterUrl = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    DurationSeconds = table.Column<int>(type: "integer", nullable: true),
                    AltEs = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    AltEn = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformMedia", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "PlatformSections",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Section = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    IsVisible = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    UpdatedBy = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformSections", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "BusinessTypeShowcases",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    BusinessType = table.Column<int>(type: "integer", nullable: false),
                    IsPublished = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    TitleEs = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    TitleEn = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    SummaryEs = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true),
                    SummaryEn = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true),
                    VideoEsId = table.Column<Guid>(type: "uuid", nullable: true),
                    VideoEnId = table.Column<Guid>(type: "uuid", nullable: true),
                    DemoAffiliateId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_BusinessTypeShowcases", x => x.Id);
                    table.ForeignKey(
                        name: "FK_BusinessTypeShowcases_Affiliates_DemoAffiliateId",
                        column: x => x.DemoAffiliateId,
                        principalTable: "Affiliates",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_BusinessTypeShowcases_PlatformMedia_VideoEnId",
                        column: x => x.VideoEnId,
                        principalTable: "PlatformMedia",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                    table.ForeignKey(
                        name: "FK_BusinessTypeShowcases_PlatformMedia_VideoEsId",
                        column: x => x.VideoEsId,
                        principalTable: "PlatformMedia",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "PlatformFeatures",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uuid", nullable: false),
                    Group = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    IsPublished = table.Column<bool>(type: "boolean", nullable: false),
                    SortOrder = table.Column<int>(type: "integer", nullable: false),
                    TitleEs = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    TitleEn = table.Column<string>(type: "character varying(160)", maxLength: 160, nullable: true),
                    TextEs = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true),
                    TextEn = table.Column<string>(type: "character varying(1200)", maxLength: 1200, nullable: true),
                    VisibleCountries = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    MediaId = table.Column<Guid>(type: "uuid", nullable: true),
                    UpdatedBy = table.Column<string>(type: "character varying(255)", maxLength: 255, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                    UpdatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PlatformFeatures", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PlatformFeatures_PlatformMedia_MediaId",
                        column: x => x.MediaId,
                        principalTable: "PlatformMedia",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateIndex(
                name: "IX_BusinessTypeShowcases_BusinessType",
                table: "BusinessTypeShowcases",
                column: "BusinessType",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_BusinessTypeShowcases_DemoAffiliateId",
                table: "BusinessTypeShowcases",
                column: "DemoAffiliateId");

            migrationBuilder.CreateIndex(
                name: "IX_BusinessTypeShowcases_VideoEnId",
                table: "BusinessTypeShowcases",
                column: "VideoEnId");

            migrationBuilder.CreateIndex(
                name: "IX_BusinessTypeShowcases_VideoEsId",
                table: "BusinessTypeShowcases",
                column: "VideoEsId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformFeatures_Group_SortOrder",
                table: "PlatformFeatures",
                columns: new[] { "Group", "SortOrder" });

            migrationBuilder.CreateIndex(
                name: "IX_PlatformFeatures_MediaId",
                table: "PlatformFeatures",
                column: "MediaId");

            migrationBuilder.CreateIndex(
                name: "IX_PlatformSections_Section",
                table: "PlatformSections",
                column: "Section",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "BusinessTypeShowcases");

            migrationBuilder.DropTable(
                name: "PlatformFaqs");

            migrationBuilder.DropTable(
                name: "PlatformFeatures");

            migrationBuilder.DropTable(
                name: "PlatformSections");

            migrationBuilder.DropTable(
                name: "PlatformMedia");

            migrationBuilder.DropColumn(
                name: "IsPlatformDemo",
                table: "Affiliates");
        }
    }
}
