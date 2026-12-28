using FocusApp.Core.Content;

namespace FocusApp.Core.Tests;

public class BrowserPolicyAclTests
{
    [Fact]
    public void Deny_rules_are_stripped()
    {
        var locked = new[]
        {
            new BrowserPolicyAce(BrowserPolicyAcl.LocalSystemSid, BrowserPolicyAcl.FullControl, Allow: true),
            new BrowserPolicyAce(BrowserPolicyAcl.AuthenticatedUserSid, BrowserPolicyAcl.ReadKey, Allow: false),
            new BrowserPolicyAce(BrowserPolicyAcl.BuiltinUsersSid, BrowserPolicyAcl.ReadKey, Allow: false),
        };

        var normalized = BrowserPolicyAcl.Normalize(locked);

        Assert.False(BrowserPolicyAcl.HasDenyRules(normalized));
        Assert.DoesNotContain(normalized, rule => !rule.Allow);
        Assert.True(BrowserPolicyAcl.AllowsUserRead(normalized, inheritanceEnabled: true));
    }

    [Fact]
    public void Inheritance_stays_enabled_after_normalization()
    {
        Assert.True(BrowserPolicyAcl.InheritanceShouldBeEnabled);

        var inheritedOnly = new[]
        {
            new BrowserPolicyAce(BrowserPolicyAcl.AuthenticatedUserSid, BrowserPolicyAcl.ReadKey, Allow: true, Inherited: true),
        };

        var normalized = BrowserPolicyAcl.Normalize(inheritedOnly);

        Assert.DoesNotContain(normalized, rule => rule.Inherited);
        Assert.True(BrowserPolicyAcl.IsNormalized(normalized, inheritanceEnabled: true));
        Assert.False(BrowserPolicyAcl.IsNormalized(normalized, inheritanceEnabled: false));
    }

    [Fact]
    public void Authenticated_users_and_builtin_users_get_read_key()
    {
        var normalized = BrowserPolicyAcl.Normalize([]);

        Assert.Contains(
            normalized,
            rule => rule.Allow
                && rule.Sid == BrowserPolicyAcl.AuthenticatedUserSid
                && rule.Rights == BrowserPolicyAcl.ReadKey);
        Assert.Contains(
            normalized,
            rule => rule.Allow
                && rule.Sid == BrowserPolicyAcl.BuiltinUsersSid
                && rule.Rights == BrowserPolicyAcl.ReadKey);
        Assert.True(BrowserPolicyAcl.AllowsUserRead(normalized, inheritanceEnabled: false));
    }

    [Fact]
    public void Local_system_and_administrators_get_full_control()
    {
        var previousProtection = new[]
        {
            new BrowserPolicyAce(BrowserPolicyAcl.LocalSystemSid, BrowserPolicyAcl.FullControl, Allow: true),
            new BrowserPolicyAce(BrowserPolicyAcl.BuiltinAdministratorsSid, BrowserPolicyAcl.ReadKey, Allow: true),
        };

        var normalized = BrowserPolicyAcl.Normalize(previousProtection);

        Assert.Contains(
            normalized,
            rule => rule.Allow
                && rule.Sid == BrowserPolicyAcl.LocalSystemSid
                && rule.Rights == BrowserPolicyAcl.FullControl);
        Assert.Contains(
            normalized,
            rule => rule.Allow
                && rule.Sid == BrowserPolicyAcl.BuiltinAdministratorsSid
                && rule.Rights == BrowserPolicyAcl.FullControl);
    }

    [Fact]
    public void Non_admin_users_do_not_get_write_rights()
    {
        var writableByUser = new[]
        {
            new BrowserPolicyAce(BrowserPolicyAcl.AuthenticatedUserSid, BrowserPolicyAcl.FullControl, Allow: true),
            new BrowserPolicyAce(BrowserPolicyAcl.BuiltinUsersSid, BrowserPolicyAcl.FullControl, Allow: true),
            new BrowserPolicyAce("S-1-5-21-1-2-3-1001", BrowserPolicyAcl.FullControl, Allow: true),
        };

        var normalized = BrowserPolicyAcl.Normalize(writableByUser);

        Assert.False(BrowserPolicyAcl.NonAdminHasWrite(normalized));
        Assert.All(
            normalized.Where(rule => !BrowserPolicyAcl.IsAdministratorSid(rule.Sid)),
            rule => Assert.False(BrowserPolicyAcl.GrantsWrite(rule.Rights)));
        Assert.Contains(
            normalized,
            rule => rule.Sid == BrowserPolicyAcl.AuthenticatedUserSid && rule.Rights == BrowserPolicyAcl.ReadKey);
        Assert.Contains(
            normalized,
            rule => rule.Sid == BrowserPolicyAcl.BuiltinUsersSid && rule.Rights == BrowserPolicyAcl.ReadKey);
    }

    [Fact]
    public void A_protected_system_only_acl_is_repaired_so_chrome_can_read()
    {
        var protectedAcl = new[]
        {
            new BrowserPolicyAce(BrowserPolicyAcl.LocalSystemSid, BrowserPolicyAcl.FullControl, Allow: true),
            new BrowserPolicyAce(BrowserPolicyAcl.BuiltinAdministratorsSid, BrowserPolicyAcl.ReadKey, Allow: true),
        };

        Assert.False(BrowserPolicyAcl.AllowsUserRead(protectedAcl, inheritanceEnabled: false));

        var normalized = BrowserPolicyAcl.Normalize(protectedAcl);

        Assert.True(BrowserPolicyAcl.IsNormalized(normalized, inheritanceEnabled: true));
        Assert.True(BrowserPolicyAcl.AllowsUserRead(normalized, inheritanceEnabled: true));
        Assert.False(BrowserPolicyAcl.NonAdminHasWrite(normalized));
    }

    [Fact]
    public void Policy_keys_include_chrome_edge_and_firefox()
    {
        Assert.Equal(@"SOFTWARE\Policies\Google\Chrome", ChromiumPolicy.ChromeKey);
        Assert.Contains(ChromiumPolicy.ChromeKey, BrowserPolicyAcl.PolicyKeys);
        Assert.Contains(ChromiumPolicy.ChromeUrlBlocklistKey, BrowserPolicyAcl.PolicyKeys);
        Assert.Contains(ChromiumPolicy.EdgeKey, BrowserPolicyAcl.PolicyKeys);
        Assert.Contains(ChromiumPolicy.EdgeUrlBlocklistKey, BrowserPolicyAcl.PolicyKeys);
        Assert.Contains(ChromiumPolicy.FirefoxKey, BrowserPolicyAcl.PolicyKeys);
        Assert.Equal(1, ChromiumPolicy.IncognitoDisabled);
    }
}
