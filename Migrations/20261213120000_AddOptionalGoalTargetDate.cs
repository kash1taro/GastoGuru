using GastoGuru.Data;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace GastoGuru.Migrations
{
    [DbContext(typeof(AppDbContext))]
    [Migration("20261213120000_AddOptionalGoalTargetDate")]
    public partial class AddOptionalGoalTargetDate : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "TargetDate",
                table: "Goals",
                type: "datetime2",
                nullable: true);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "TargetDate",
                table: "Goals");
        }
    }
}
