using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedTour.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class Shortlists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "ChosenEntryId",
                table: "Cases",
                type: "int",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "FeePaidAt",
                table: "Cases",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Recommendation",
                table: "Cases",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "ShareConsentAt",
                table: "Cases",
                type: "datetimeoffset",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "Summary",
                table: "Cases",
                type: "nvarchar(max)",
                nullable: false,
                defaultValue: "");

            migrationBuilder.CreateTable(
                name: "Shortlist",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    PatientCaseId = table.Column<int>(type: "int", nullable: false),
                    DoctorProfileId = table.Column<int>(type: "int", nullable: false),
                    Reason = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Interest = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Withdrawn = table.Column<bool>(type: "bit", nullable: false),
                    RespondedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    Declined = table.Column<bool>(type: "bit", nullable: false),
                    Opinion = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    QuoteUsdMinor = table.Column<long>(type: "bigint", nullable: false),
                    ConsultFeeUsdMinor = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Shortlist", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Shortlist_Cases_PatientCaseId",
                        column: x => x.PatientCaseId,
                        principalTable: "Cases",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_Shortlist_Doctors_DoctorProfileId",
                        column: x => x.DoctorProfileId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "DoctorMessage",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ShortlistEntryId = table.Column<int>(type: "int", nullable: false),
                    FromDoctor = table.Column<bool>(type: "bit", nullable: false),
                    ByName = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Body = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    At = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoctorMessage", x => x.Id);
                    table.ForeignKey(
                        name: "FK_DoctorMessage_Shortlist_ShortlistEntryId",
                        column: x => x.ShortlistEntryId,
                        principalTable: "Shortlist",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DoctorMessage_ShortlistEntryId",
                table: "DoctorMessage",
                column: "ShortlistEntryId");

            migrationBuilder.CreateIndex(
                name: "IX_Shortlist_DoctorProfileId",
                table: "Shortlist",
                column: "DoctorProfileId");

            migrationBuilder.CreateIndex(
                name: "IX_Shortlist_PatientCaseId_DoctorProfileId",
                table: "Shortlist",
                columns: new[] { "PatientCaseId", "DoctorProfileId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DoctorMessage");

            migrationBuilder.DropTable(
                name: "Shortlist");

            migrationBuilder.DropColumn(
                name: "ChosenEntryId",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "FeePaidAt",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "Recommendation",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "ShareConsentAt",
                table: "Cases");

            migrationBuilder.DropColumn(
                name: "Summary",
                table: "Cases");
        }
    }
}
