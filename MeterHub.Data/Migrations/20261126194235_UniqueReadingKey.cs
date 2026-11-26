using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MeterHub.Data.Migrations
{
    /// <inheritdoc />
    public partial class UniqueReadingKey : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Readings_MeterSerial_Timestamp",
                table: "Readings");

            migrationBuilder.CreateIndex(
                name: "IX_Readings_MeterSerial_ObisCode_Timestamp",
                table: "Readings",
                columns: new[] { "MeterSerial", "ObisCode", "Timestamp" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Readings_MeterSerial_ObisCode_Timestamp",
                table: "Readings");

            migrationBuilder.CreateIndex(
                name: "IX_Readings_MeterSerial_Timestamp",
                table: "Readings",
                columns: new[] { "MeterSerial", "Timestamp" });
        }
    }
}
