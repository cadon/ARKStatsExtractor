using ASB.Application;
using ASB.Infrastructure;
using ASB.UI.Localization;
using Microsoft.Extensions.DependencyInjection;

namespace ASB.UI.Services
{
    public static class ServiceCollectionExtensions
    {
        /// <summary>
        /// Adds everything the interface needs except <see cref="IDesktop"/> and <see cref="IGameScreen"/>.
        /// </summary>
        public static IServiceCollection AddAsbUi(this IServiceCollection services, string preferencesPath)
        {
            // the game values are static in the original classes, so there is only one library per process
            services.AddSingleton(_ => new PreferencesStore(preferencesPath));
            services.AddSingleton(p => p.GetRequiredService<PreferencesStore>().Current);
            services.AddSingleton<GameData>();
            services.AddSingleton<TopStatsService>();
            services.AddSingleton<LibraryService>();
            services.AddSingleton<ExtractionService>();
            services.AddSingleton<MutationResolutionService>();
            services.AddSingleton<CreatureImportService>();
            services.AddSingleton<ExtractionDiagnosisService>();
            services.AddSingleton<BreedingRecommendationService>();
            services.AddSingleton<NameSuggestionService>();
            services.AddSingleton<CombinationService>();
            services.AddSingleton<CreatureExchangeService>();
            services.AddSingleton<SavegameService>();
            services.AddSingleton<SavegameDownload>();
            services.AddSingleton<ServerSettingsDownload>();
            services.AddSingleton<ServerSettingsService>();
            services.AddSingleton<TamingService>();
            services.AddSingleton<RaisingService>();
            services.AddSingleton<TrackingService>();
            services.AddSingleton<ExportFolder>();
            services.AddSingleton<GameDataUpdateService>();
            services.AddSingleton<AppUpdateService>();
            services.AddSingleton<SpeciesImageService>();
            services.AddSingleton<StatOverrideService>();
            services.AddSingleton<SpeciesDiscoveryService>();
            services.AddSingleton<ExportGunConnection>();
            services.AddSingleton<ExtractionTestService>();
            services.AddSingleton<ScreenReader>();
            services.AddSingleton<ScreenTemplates>();

            services.AddScoped<Texts>();
            services.AddScoped<Display>();
            services.AddScoped<Browser>();
            services.AddScoped<Toaster>();
            services.AddScoped<AppState>();
            services.AddScoped<ImportDefaults>();
            services.AddScoped<ExportedFiles>();
            services.AddScoped<AddFlow>();
            services.AddScoped<ScreenCreatures>();
            services.AddScoped<GameOverlay>();
            services.AddScoped<ExportGunReceiver>();
            services.AddScoped<LibraryView>();
            services.AddScoped<BreedingView>();
            services.AddScoped<CreatureImage>();
            services.AddScoped<LibraryActions>();
            services.AddScoped<ImportActions>();
            services.AddScoped<AppUpdate>();
            services.AddScoped<TimerAlarm>();
            services.AddScoped<ExtractionTests>();
            services.AddScoped<Startup>();
            return services;
        }
    }
}
