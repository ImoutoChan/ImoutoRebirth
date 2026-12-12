using System.Reflection;
using ImoutoRebirth.Common.Cqrs;
using ImoutoRebirth.Lilin.Application.FileInfoSlice;
using ImoutoRebirth.Lilin.Application.TagSlice;
using Microsoft.Extensions.DependencyInjection;

namespace ImoutoRebirth.Lilin.Application;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddLilinApplication(
        this IServiceCollection services,
        params Assembly[] registerAssemblies)
    {
        services.AddDefaultMediatR(x =>
        {
            x.RegisterServicesFromAssemblyContaining<CreateTagCommandHandler>();
            x.RegisterServicesFromAssemblies(registerAssemblies);
        });
        services.AddLoggingBehavior();
        services.AddTransactionBehavior();

        services.AddTransient<IFileMetadataUpdater, FileMetadataUpdater>();
        services.AddMemoryCache();

        return services;
    }
}
