using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicSense.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddReviewPhoto : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PhotoPath",
                table: "IssueVerifications",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "PhotoPath",
                table: "IssueVerifications");
        }
    }
}
