using Hack.Cassandra.Auth;
using Hack.Cassandra.Hubs;
using Hack.Cassandra.Securities;
using Hack.Core.Securities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hack.Cassandra
{
    public static class CassandraServiceCollectionExtensions
    {
        public const string AuthClientName = "cassandra-auth";
        public const string HttpClientName = "cassandra";

        public static IServiceCollection AddCassandra(this IServiceCollection services, IConfiguration configuration)
        {
            services.Configure<CassandraOptions>(configuration.GetSection(CassandraOptions.SectionName));
            var options = configuration.GetSection(CassandraOptions.SectionName).Get<CassandraOptions>()
                          ?? new CassandraOptions();

            // Сессия
            services.AddHttpClient(AuthClientName, client => client.BaseAddress = new Uri(options.BaseUrl));
            services.AddSingleton<CassandraAuthClient>();
            services.AddSingleton<CassandraSession>();
            services.AddHostedService(sp => sp.GetRequiredService<CassandraSession>());

            // ФинИнструменты
            services.AddSingleton<SecurityCatalog>();
            services.AddSingleton<ISecurityCatalog>(sp => sp.GetRequiredService<SecurityCatalog>());
            services.AddHostedService(sp => sp.GetRequiredService<SecurityCatalog>());

            // Хабы до API платформы
            services.AddSingleton<UpstreamHubManager>();
            services.AddHostedService(sp => sp.GetRequiredService<UpstreamHubManager>());

            // Обработчик для авторизации
            services.AddTransient<AuthDelegatingHandler>();
            services.AddHttpClient(HttpClientName, client => client.BaseAddress = new Uri(options.BaseUrl))
                    .AddHttpMessageHandler<AuthDelegatingHandler>();

            return services;
        }
    }
}
