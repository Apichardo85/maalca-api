using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Maalca.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class AddLanguagePolicyAndCustomerDuplicates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "PossibleDuplicateOfId",
                table: "Customers",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "LanguagePolicy",
                table: "Affiliates",
                type: "character varying(20)",
                maxLength: 20,
                nullable: false,
                defaultValue: "visitor");

            migrationBuilder.CreateIndex(
                name: "IX_Customers_PossibleDuplicateOfId",
                table: "Customers",
                column: "PossibleDuplicateOfId");

            migrationBuilder.AddForeignKey(
                name: "FK_Customers_Customers_PossibleDuplicateOfId",
                table: "Customers",
                column: "PossibleDuplicateOfId",
                principalTable: "Customers",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Customers_Customers_PossibleDuplicateOfId",
                table: "Customers");

            migrationBuilder.DropIndex(
                name: "IX_Customers_PossibleDuplicateOfId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "PossibleDuplicateOfId",
                table: "Customers");

            migrationBuilder.DropColumn(
                name: "LanguagePolicy",
                table: "Affiliates");
        }
    }
}
