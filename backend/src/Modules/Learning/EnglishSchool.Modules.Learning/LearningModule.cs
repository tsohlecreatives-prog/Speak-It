using EnglishSchool.Modules.Learning.Contracts;
using EnglishSchool.Modules.Learning.Features;
using EnglishSchool.Modules.Learning.Infrastructure;
using EnglishSchool.SharedKernel.Modules;
using EnglishSchool.SharedKernel.Outbox;
using EnglishSchool.SharedKernel.Persistence;
using FluentValidation;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace EnglishSchool.Modules.Learning;

/// <summary>Lesson progress, completion and notes (Stage 3 step 3). The video resume position follows with the player.</summary>
public sealed class LearningModule : IModule
{
    public string Name => LearningModuleDbContext.Schema;

    public void AddServices(IServiceCollection services, IConfiguration configuration) =>
        services.AddLearningModule(configuration);

    public void MapEndpoints(IEndpointRouteBuilder api)
    {
        var learning = api.MapGroup("/learning")
            .WithTags("Learning")
            .RequireAuthorization()
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        learning.MapProgressEndpoints();
        learning.MapNotesEndpoints();
    }
}

public static class LearningModuleExtensions
{
    public static IServiceCollection AddLearningModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database") ?? string.Empty;

        services.AddDbContext<LearningModuleDbContext>((sp, options) =>
            options.UseLearningDatabase(connectionString).UseOutbox(sp));
        services.AddModuleDatabase<LearningModuleDbContext>();
        services.AddModuleOutbox<LearningModuleDbContext>();

        services.AddScoped<ProgressHandler>();
        services.AddScoped<NotesHandler>();
        services.AddValidatorsFromAssemblyContaining<LearningModule>(includeInternalTypes: true);
        services.AddScoped<ILearningModule, LearningModuleApi>();
        return services;
    }
}
