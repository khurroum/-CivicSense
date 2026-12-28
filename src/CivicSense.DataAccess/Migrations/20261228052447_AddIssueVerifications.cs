using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CivicSense.DataAccess.Migrations
{
    /// <inheritdoc />
    public partial class AddIssueVerifications : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "IssueVerifications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    IssueId = table.Column<int>(type: "int", nullable: false),
                    Round = table.Column<int>(type: "int", nullable: false),
                    ReporterId = table.Column<int>(type: "int", nullable: false),
                    IsComplete = table.Column<bool>(type: "bit", nullable: false),
                    Rating = table.Column<int>(type: "int", nullable: false),
                    Comment = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    AdminDecision = table.Column<byte>(type: "tinyint", nullable: true),
                    DecidedById = table.Column<int>(type: "int", nullable: true),
                    AdminNote = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    DecidedAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    RowVersion = table.Column<byte[]>(type: "rowversion", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_IssueVerifications", x => x.Id);
                    table.CheckConstraint("CK_IssueVerifications_Rating", "[Rating] BETWEEN 1 AND 5");
                    table.ForeignKey(
                        name: "FK_IssueVerifications_Issues_IssueId",
                        column: x => x.IssueId,
                        principalTable: "Issues",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_IssueVerifications_Users_DecidedById",
                        column: x => x.DecidedById,
                        principalTable: "Users",
                        principalColumn: "Id");
                    table.ForeignKey(
                        name: "FK_IssueVerifications_Users_ReporterId",
                        column: x => x.ReporterId,
                        principalTable: "Users",
                        principalColumn: "Id");
                });

            migrationBuilder.CreateIndex(
                name: "IX_IssueVerifications_DecidedById",
                table: "IssueVerifications",
                column: "DecidedById");

            migrationBuilder.CreateIndex(
                name: "IX_IssueVerifications_IssueId_Round",
                table: "IssueVerifications",
                columns: new[] { "IssueId", "Round" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_IssueVerifications_ReporterId",
                table: "IssueVerifications",
                column: "ReporterId");

            // Reporters who already confirmed the resolution on
            // the Feedback page do not have to verify it again.
            // (IssueType 1 = public civic, Status 5 = Resolved)
            migrationBuilder.Sql(@"
                INSERT INTO IssueVerifications
                    (IssueId, Round, ReporterId, IsComplete,
                     Rating, Comment, CreatedAt)
                SELECT f.IssueId, 1, f.UserId, 1,
                       f.Rating, LEFT(f.Comment, 1000), f.CreatedAt
                FROM Feedbacks f
                INNER JOIN Issues i
                    ON i.Id = f.IssueId AND i.ReporterId = f.UserId
                WHERE f.IsResolutionConfirmed = 1
                  AND i.IssueType = 1
                  AND i.Status = 5;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "IssueVerifications");
        }
    }
}
