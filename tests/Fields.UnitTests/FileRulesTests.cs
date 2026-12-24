using System.Text;
using Common.Files;
using Fields.Domain;
using Fields.Features;
using Shouldly;

namespace Fields.UnitTests;

public sealed class FileRulesTests
{
    [Fact]
    public void The_type_should_come_from_the_first_bytes()
    {
        FileType.Detect("%PDF-1.7"u8).ShouldBe(FileType.Pdf);
        FileType.Detect([0xFF, 0xD8, 0xFF, 0xE0]).ShouldBe(FileType.Jpeg);
        FileType.Detect([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]).ShouldBe(FileType.Png);
        FileType.Detect(Encoding.UTF8.GetBytes("<html>")).ShouldBeNull();
        FileType.Detect([]).ShouldBeNull();
    }

    [Theory]
    [InlineData("çıxarış.pdf", "çıxarış.pdf")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("C:\\docs\\a.pdf", "a.pdf")]
    [InlineData("a\r\nSet-Cookie: x.pdf", "aSet-Cookie: x.pdf")]
    [InlineData("  ", "file")]
    [InlineData(null, "file")]
    public void A_file_name_should_lose_paths_and_control_characters(string? name, string expected) =>
        UploadFile.SafeName(name).ShouldBe(expected);
}
