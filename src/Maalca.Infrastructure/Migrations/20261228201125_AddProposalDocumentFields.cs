using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddProposalDocumentFields : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ContactName",
                table: "Proposals",
                type: "character varying(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TaxLabel",
                table: "Proposals",
                type: "character varying(40)",
                maxLength: 40,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Terms",
                table: "Proposals",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProposalDefaultTerms",
                table: "Affiliates",
                type: "character varying(2000)",
                maxLength: 2000,
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "ProposalDefaultValidityDays",
                table: "Affiliates",
                type: "integer",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ContactName",
                table: "Proposals");

            migrationBuilder.DropColumn(
                name: "TaxLabel",
                table: "Proposals");

            migrationBuilder.DropColumn(
                name: "Terms",
                table: "Proposals");

            migrationBuilder.DropColumn(
                name: "ProposalDefaultTerms",
                table: "Affiliates");

            migrationBuilder.DropColumn(
                name: "ProposalDefaultValidityDays",
                table: "Affiliates");
        }
    }
}
