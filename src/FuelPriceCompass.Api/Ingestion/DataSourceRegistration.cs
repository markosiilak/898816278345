using FuelPriceCompass.Api.Ingestion.Sources;

namespace FuelPriceCompass.Api.Ingestion;

public static class DataSourceRegistration
{
    // The sources in the order a refresh runs them. Adding a source is one class plus one line here.
    public static IServiceCollection AddDataSources(this IServiceCollection services)
    {
        services.AddScoped<IDataSource, OilBulletinSource>();
        services.AddScoped<IDataSource, ProductPriceSource>();
        services.AddScoped<IDataSource, BrentSource>();
        services.AddScoped<IDataSource, EcbFxSource>();
        services.AddScoped<IDataSource, EurostatDemandSource>();
        services.AddScoped<IDataSource, EmtaSalesSource>();
        services.AddScoped<IDataSource, EleringElectricitySource>();
        services.AddScoped<IngestionService>();
        return services;
    }
}
