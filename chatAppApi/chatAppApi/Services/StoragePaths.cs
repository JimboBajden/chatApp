namespace chatAppApi.Services;

public class StoragePaths
{
    public string UploadsRoot { get; }
    public string AvatarsDir => Path.Combine(UploadsRoot, "avatars");
    public string? DataProtectionKeysDir { get; }

    public StoragePaths(IConfiguration config, IHostEnvironment env)
    {
        var isAzureAppService = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("WEBSITE_SITE_NAME"));

        var configuredUploads = config["Storage:UploadsPath"];
        if (!string.IsNullOrWhiteSpace(configuredUploads))
        {
            UploadsRoot = configuredUploads;
        }
        else if (isAzureAppService && OperatingSystem.IsLinux())
        {
            // /home persists across restarts and redeployments on Azure App Service Linux
            UploadsRoot = "/home/data/chatapp/uploads";
        }
        else
        {
            UploadsRoot = Path.Combine(env.ContentRootPath, "wwwroot", "uploads");
        }

        var configuredKeys = config["Storage:DataProtectionKeysPath"];
        if (!string.IsNullOrWhiteSpace(configuredKeys))
        {
            DataProtectionKeysDir = configuredKeys;
        }
        else if (isAzureAppService && OperatingSystem.IsLinux())
        {
            DataProtectionKeysDir = "/home/data/chatapp/keys";
        }

        Directory.CreateDirectory(AvatarsDir);
        if (!string.IsNullOrEmpty(DataProtectionKeysDir))
        {
            Directory.CreateDirectory(DataProtectionKeysDir);
        }
    }
}
