using AklatKamay.Client.Pages;
using AklatKamay.Client.Services;
using AklatKamay.Shared.Common;
using AklatKamay.Shared.Contracts;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace AklatKamay.Client.Tests;

public class AccountPageTests : StudioTest
{
    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    private void LogIn(string url)
    {
        Navigation.NavigateTo(url);
        var cut = Render<Login>();
        cut.Find("#email").Input("ana@test.local");
        cut.Find("#password").Input("secret-password");
        cut.Find("form").Submit();
    }

    [Theory]
    [InlineData("login", "app")]
    [InlineData("login?returnUrl=writing%3Ftool%3Dgrammar", "writing?tool=grammar")]
    [InlineData("login?returnUrl=https%3A%2F%2Fevil.example", "app")]
    [InlineData("login?returnUrl=%2F%2Fevil.example", "app")]
    [InlineData("login?returnUrl=app%3Aevil", "app")]
    public void Login_only_returns_to_pages_in_this_app(string url, string expected)
    {
        LogIn(url);

        Assert.Equal(Navigation.BaseUri + expected, Navigation.Uri);
    }

    [Fact]
    public void Admins_land_on_the_admin_panel()
    {
        Account.LoginReply = Result<UserDto>.Ok(new("Boss", "boss@test.local", true));

        LogIn("login");

        Assert.Equal(Navigation.BaseUri + "admin", Navigation.Uri);
    }

    [Fact]
    public void Register_checks_that_the_passwords_match()
    {
        var cut = Render<Register>();
        cut.Find("#name").Input("Ana");
        cut.Find("#email").Input("ana@test.local");
        cut.Find("#password").Input("secret-password");
        cut.Find("#confirm").Input("different-password");

        cut.Find("form").Submit();

        Assert.Contains("don't match", cut.Find("[role=alert]").TextContent);
        Assert.Empty(Account.Calls);
    }

    [Fact]
    public void Register_asks_the_person_to_check_their_email_when_needed()
    {
        Account.MustConfirm = true;
        var cut = Render<Register>();
        cut.Find("#name").Input("Ana");
        cut.Find("#email").Input("ana@test.local");
        cut.Find("#password").Input("secret-password");
        cut.Find("#confirm").Input("secret-password");

        cut.Find("form").Submit();

        Assert.EndsWith("confirm-email?email=ana%40test.local", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void Turning_on_two_step_login_shows_the_key_then_recovery_codes()
    {
        Account.User = new("Ana", "ana@test.local", false);
        var cut = Render<AklatKamay.Client.Components.AccountSettings>();

        cut.Find("#two-step-start").Click();
        Assert.Contains("ABCD EFGH", cut.Markup);
        cut.Find("#two-step-code").Input("123456");
        cut.Find("#two-step-on").Click();

        Assert.Contains("aaaaa-bbbbb", cut.Markup);
    }

    [Theory]
    [InlineData(true, "reset-password?email=ana%40test.local", "")]
    [InlineData(false, "", "can't send email yet")]
    public void Forgot_password_moves_on_only_when_a_code_was_sent(bool configured, string page, string message)
    {
        Account.EmailConfigured = configured;
        var cut = Render<ForgotPassword>();
        cut.Find("#email").Input("ana@test.local");

        cut.Find("form").Submit();

        if (configured) Assert.EndsWith(page, Services.GetRequiredService<NavigationManager>().Uri);
        else Assert.Contains(message, cut.Markup);
    }

    [Fact]
    public void Reset_asks_for_the_code_from_the_email()
    {
        var cut = Render<ResetPassword>();
        cut.Find("#email").Input("ana@test.local");
        cut.Find("#email-code").Input("123456");
        cut.Find("#password").Input("a-brand-new-one-42");
        cut.Find("#confirm").Input("a-brand-new-one-42");

        cut.Find("form").Submit();

        Assert.Contains("password was changed", cut.Markup);
    }

    [Fact]
    public void The_dashboard_shows_totals_tools_and_what_is_not_set_up()
    {
        var cut = Render<AdminDashboard>();

        Assert.Equal("4", cut.Find("[data-stat=customers]").TextContent);
        Assert.Equal("2", cut.Find("[data-stat=new]").TextContent);
        Assert.Equal(7, cut.FindAll(".columns-chart li").Count);
        Assert.Equal(["Merge", "AI check"], cut.FindAll(".rows-chart li > span:first-child").Select(e => e.TextContent));
        Assert.Contains("Not set up", cut.Find(".off").TextContent);
    }

    [Fact]
    public void Deleting_a_user_asks_first_and_admins_have_no_actions()
    {
        var cut = Render<AdminUsers>();
        Assert.Single(cut.FindAll("button.delete"));

        cut.Find("button.delete").Click();
        Assert.Empty(Account.Calls);
        cut.Find("button.confirm").Click();

        Assert.Equal("delete 2", Assert.Single(Account.Calls));
        Assert.DoesNotContain("ben@test.local", cut.Markup);
    }
}
