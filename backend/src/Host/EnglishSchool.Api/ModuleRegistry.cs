using EnglishSchool.Modules.Catalogue;
using EnglishSchool.Modules.Enrolment;
using EnglishSchool.Modules.Learning;
using EnglishSchool.Modules.Identity;
using EnglishSchool.Modules.Media;
using EnglishSchool.Modules.Notifications;
using EnglishSchool.SharedKernel.Modules;

namespace EnglishSchool.Api;

/// <summary>Every module the Host runs. Adding a module is one line here.</summary>
internal static class ModuleRegistry
{
    public static IReadOnlyList<IModule> All { get; } =
    [
        new IdentityModule(),
        new CatalogueModule(),
        new MediaModule(),
        new EnrolmentModule(),
        new LearningModule(),
        new NotificationsModule(),
    ];
}
