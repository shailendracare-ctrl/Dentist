using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MedTour.Web.Data.Migrations
{
    /// <inheritdoc />
    public partial class DoctorTreatments : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "DoctorTreatment",
                columns: table => new
                {
                    DoctorProfileId = table.Column<int>(type: "int", nullable: false),
                    TreatmentId = table.Column<int>(type: "int", nullable: false),
                    Confirmed = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_DoctorTreatment", x => new { x.DoctorProfileId, x.TreatmentId });
                    table.ForeignKey(
                        name: "FK_DoctorTreatment_Doctors_DoctorProfileId",
                        column: x => x.DoctorProfileId,
                        principalTable: "Doctors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_DoctorTreatment_Treatments_TreatmentId",
                        column: x => x.TreatmentId,
                        principalTable: "Treatments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_DoctorTreatment_TreatmentId",
                table: "DoctorTreatment",
                column: "TreatmentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "DoctorTreatment");
        }
    }
}
