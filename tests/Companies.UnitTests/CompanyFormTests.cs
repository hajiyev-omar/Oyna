using Companies.Domain;
using Companies.Features;
using Shouldly;

namespace Companies.UnitTests;

public sealed class CompanyFormTests
{
    private static readonly CompanyForm Full = new(
        "Test MMC", "1400000001", "test-mmc.example", "Test HR", "+994500000001", "hr@test-mmc.example");

    [Theory]
    [InlineData("Test-MMC.Example", "test-mmc.example")]
    [InlineData(" @test.az ", "test.az")]
    [InlineData("@", null)]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void The_domain_should_have_one_spelling(string? typed, string? saved) =>
        new CompanyForm(EmailDomain: typed).Cleaned().EmailDomain.ShouldBe(saved);

    [Fact]
    public void Missing_should_name_the_empty_parts()
    {
        Full.Missing().ShouldBeEmpty();
        new CompanyForm(CompanyName: " ", ContactName: "Test HR").Cleaned().Missing()
            .ShouldBe(["companyName", "voen", "emailDomain", "contactPhone", "contactEmail"]);
    }

    [Theory]
    [InlineData("test.az", true)]
    [InlineData("mail.test-mmc.com.az", true)]
    [InlineData("xn--e1afmkfd.xn--p1ai", true)]
    [InlineData("test", false)]
    [InlineData("test.", false)]
    [InlineData(".az", false)]
    [InlineData("-test.az", false)]
    [InlineData("te st.az", false)]
    [InlineData("hr@test.az", false)]
    [InlineData("https://test.az", false)]
    [InlineData("192.168.0.1", false)]
    [InlineData("test.az\n", false)]
    public void A_domain_should_be_a_host_name(string domain, bool valid) => EmailDomain.IsValid(domain).ShouldBe(valid);

    [Fact]
    public void An_empty_form_and_a_full_one_should_pass()
    {
        ErrorsOf(new CompanyForm()).ShouldBeEmpty();
        ErrorsOf(Full).ShouldBeEmpty();
    }

    [Fact]
    public void Each_wrong_value_should_be_named()
    {
        ErrorsOf(Full with { CompanyName = new string('a', 201) }).ShouldBe(["CompanyName"]);
        ErrorsOf(Full with { Voen = "140000000" }).ShouldBe(["Voen"]);
        ErrorsOf(Full with { EmailDomain = "test" }).ShouldBe(["EmailDomain"]);
        ErrorsOf(Full with { EmailDomain = "gmail.com" }).ShouldBe(["EmailDomain"]);
        ErrorsOf(Full with { ContactName = new string('a', 201) }).ShouldBe(["ContactName"]);
        ErrorsOf(Full with { ContactPhone = "0500000001" }).ShouldBe(["ContactPhone"]);
        ErrorsOf(Full with { ContactEmail = "hr" }).ShouldBe(["ContactEmail"]);
    }

    [Theory]
    [InlineData("şəhadətnamə.pdf", "şəhadətnamə.pdf")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("C:\\docs\\a.pdf", "a.pdf")]
    [InlineData("a\r\nSet-Cookie: x.pdf", "aSet-Cookie: x.pdf")]
    [InlineData(null, "file")]
    public void A_file_name_should_lose_paths_and_control_characters(string? name, string expected) =>
        UploadCompanyDocument.SafeName(name).ShouldBe(expected);

    private static string[] ErrorsOf(CompanyForm form) =>
        [.. new SaveCompanyApplication.Validator().Validate(new SaveCompanyApplication.Command(Guid.NewGuid(), form))
            .Errors.Select(e => e.PropertyName).Distinct()];
}
