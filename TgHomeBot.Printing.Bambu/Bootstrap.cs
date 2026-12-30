using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace TgHomeBot.Printing.Bambu;

public static class Bootstrap
{
    public static IServiceCollection AddBambu(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<BambuOptions>().Configure(options => configuration.GetSection("Bambu").Bind(options));

        services.AddSingleton<IMessageSigner, MessageSigner>();
        services.AddSingleton<IBambuPrinter, BambuPrinter>();
        services.AddSingleton<IBambuFileUploader, BambuFileUploader>();
        services.AddSingleton<IBambuCamera, BambuCamera>();
        services.AddHttpClient<IBambuCloudClient, BambuCloudClient>();

        return services;
    }
}
