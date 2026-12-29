namespace SupportDesk.SharedKernel.Security;

public static class Policies
{
    public const string Staff = "staff";
    public const string Manager = "manager";
    public const string Admin = "admin";
    public const string Customer = "customer";
}

public static class RateLimits
{
    public const string SignIn = "sign-in";
    public const string Uploads = "uploads";
    public const string Exports = "exports";
    public const string Live = "live";
}

public static class HeaderPolicies
{
    public const string Download = "download";
    public const string ApiDocs = "api-docs";
}
