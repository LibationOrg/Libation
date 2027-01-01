using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataLayer.Postgres.Migrations;

/// <inheritdoc />
public partial class _20261228210710_AddUserEditedBookMetadata : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "HasUserEditedDescription",
            table: "Books",
            type: "boolean",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AddColumn<bool>(
            name: "HasUserEditedTitle",
            table: "Books",
            type: "boolean",
            nullable: false,
            defaultValue: false);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "HasUserEditedDescription",
            table: "Books");

        migrationBuilder.DropColumn(
            name: "HasUserEditedTitle",
            table: "Books");
    }
}
