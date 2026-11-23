using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hack.Cassandra.Auth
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

            services.AddHttpClient(AuthClientName, client => client.BaseAddress = new Uri(options.BaseUrl));
            services.AddSingleton<CassandraAuthClient>();
            services.AddSingleton<CassandraSession>();
            services.AddHostedService(sp => sp.GetRequiredService<CassandraSession>());

            services.AddTransient<AuthDelegatingHandler>();
            services.AddHttpClient(HttpClientName, client => client.BaseAddress = new Uri(options.BaseUrl))
                    .AddHttpMessageHandler<AuthDelegatingHandler>();

            return services;
        }
    }
}
