using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace ExpenseDashboard.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddKeywordRuleExclusions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ExcludedKeywords",
                table: "KeywordRules",
                type: "TEXT",
                nullable: false,
                defaultValue: "[]");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "ExcludedKeywords",
                table: "KeywordRules");
        }
    }
}
