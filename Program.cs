using Hangfire;
using Hangfire.MySql;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MudBlazor.Services;
using MySql.Data.MySqlClient;
using SmartHouse.Modules.AiAssistant.Interfaces;
using SmartHouse.Modules.AiAssistant.Services;
using SmartHouse.Modules.Approval.Interface;
using SmartHouse.Modules.Approval.Service;
using SmartHouse.Modules.BackgroundJobs.Interface;
using SmartHouse.Modules.BackgroundJobs.Notifications;
using SmartHouse.Modules.Dashboard.Interface;
using SmartHouse.Modules.Execution.Ai.Extensions;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Services;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Extensions;
using SmartHouse.Modules.Execution.Governance.Extensions;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Extensions;
using SmartHouse.Modules.Execution.Governance.Platform.Extensions;
using SmartHouse.Modules.Execution.Integration.Extensions;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Realtime;
using SmartHouse.Modules.Execution.Intelligence.Extensions;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Extensions;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Security;
using SmartHouse.Modules.Execution.Outbox.Services;
using SmartHouse.Modules.Execution.Readiness;
using SmartHouse.Modules.Execution.Repositories;
using SmartHouse.Modules.Execution.Security;
using SmartHouse.Modules.Execution.Services;
using SmartHouse.Modules.Execution.StateMachine;
using SmartHouse.Modules.Security.Authentication.Interfaces;
using SmartHouse.Modules.Security.Authentication.Notifications.Hub;
using SmartHouse.Modules.Security.Authentication.Notifications.Hubs;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Options;
using SmartHouse.Modules.Security.Authentication.Notifications.Services;
using SmartHouse.Modules.Security.Authentication.Options;
using SmartHouse.Modules.Security.Authentication.Services;
using SmartHouse.Modules.Security.Authentication.State;
using SmartHouse.Modules.Security.Authorization.Interfaces;
using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Authorization.Services;
using SmartHouse.Modules.Security.Common.Services;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Database.Interfaces;
using SmartHouse.Modules.Security.Database.Options;
using SmartHouse.Modules.Security.Database.Service;
using SmartHouse.Modules.Security.Database.Transactions;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Security.Identity.Passwords;
using SmartHouse.Modules.Security.Identity.Tokens;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Modules.Workflow.Service;
using SmartHouse.Pages.Dashboard;
using SmartHouse.Pages.Dashboard.Services;
using SmartHouse.Pages.Progresstracking.Milestones;
using SmartHouse.Pages.Progresstracking.Milestones.Interfaces;
using SmartHouse.Pages.Progresstracking.Milestones.Services;
using SmartHouse.Pages.Project_Notification.Services;
using SmartHouse.Pages.Projectinitialization.Projects;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Service;
using SmartHouse.Pages.Projectinitialization.ResourceAllocation.Services;
using SmartHouse.Pages.Projectinitialization.Resources;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using SmartHouse.Pages.Projectinitialization.Resources.Services;
using SmartHouse.Pages.Projectinitialization.Tasks;
using SmartHouse.Pages.Projectinitialization.Tasks.Interfaces;
using SmartHouse.Pages.Projectinitialization.Tasks.Services;
using SmartHouse.Pages.Users;
using Syncfusion.Blazor;
using System.Text;
using System.Transactions;

var builder = WebApplication.CreateBuilder(args);

LoadEnvironmentFile(".env", builder.Configuration);

ConfigureUi(builder);
ConfigureAuthentication(builder);
ConfigureDatabase(builder);
ConfigureSecurityAndIdentity(builder);
ConfigureApplicationServices(builder);
ConfigureExecutionModule(builder);
ConfigureAiAssistant(builder);
ConfigureHangfire(builder);

var app = builder.Build();

await ValidateApplicationRegistrationsAsync(app.Services);

await BootstrapApplicationAsync(app.Services);

ConfigureHttpPipeline(app);

await app.RunAsync();

static void ConfigureUi(WebApplicationBuilder builder)
{
    builder.Services.AddMudServices();
    builder.Services.AddRazorPages();
    builder.Services.AddBootstrapBlazor();

    Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense(
        "Ngo9BigBOggjHTQxAR8/V1JHaF5cWWdCf1FpRmJGdld5fUVHYVZUTXxaS00DNHVRdkdlWXlfeHRWRmlYV0B+XEtWYEo=");

    builder.Services.AddSyncfusionBlazor();

    builder.Services
        .AddServerSideBlazor()
        .AddHubOptions(options =>
        {
            options.MaximumReceiveMessageSize = 102_400_000;
        });

    // Required for custom application hubs.
    builder.Services.AddSignalR();
}

static void ConfigureAuthentication(WebApplicationBuilder builder)
{
    builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection(JwtOptions.SectionName));
    var jwtOptions = builder.Configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? throw new InvalidOperationException("JWT configuration is missing.");
    if (string.IsNullOrWhiteSpace(jwtOptions.SigningKey))
    {
        throw new InvalidOperationException(
            "JWT signing key is missing.");
    }

    if (string.IsNullOrWhiteSpace(jwtOptions.Issuer))
    {
        throw new InvalidOperationException(
            "JWT issuer is missing.");
    }

    if (string.IsNullOrWhiteSpace(jwtOptions.Audience))
    {
        throw new InvalidOperationException(
            "JWT audience is missing.");
    }

    builder.Services
        .AddAuthentication(
            JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.RequireHttpsMetadata =
                !builder.Environment.IsDevelopment();

            options.SaveToken = false;

            options.TokenValidationParameters =
                new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtOptions.Issuer,

                    ValidateAudience = true,
                    ValidAudience = jwtOptions.Audience,

                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey =
                        new SymmetricSecurityKey(
                            Encoding.UTF8.GetBytes(
                                jwtOptions.SigningKey)),

                    ValidateLifetime = true,
                    RequireExpirationTime = true,
                    RequireSignedTokens = true,

                    ClockSkew = TimeSpan.FromSeconds(
                        jwtOptions.ClockSkewSeconds)
                };

            options.Events = new JwtBearerEvents
            {
                OnMessageReceived = context =>
                {
                    var accessToken =
                        context.Request.Query["access_token"];

                    var path = context.HttpContext.Request.Path;

                    var isSupportedHub =
                        path.StartsWithSegments(
                            "/execution-realtime-hub") ||
                        path.StartsWithSegments(
                            "/notification-center-hub");

                    if (!string.IsNullOrWhiteSpace(accessToken) &&
                        isSupportedHub)
                    {
                        context.Token = accessToken;
                    }

                    return Task.CompletedTask;
                }
            };
        });

    builder.Services.AddAuthorization();

    builder.Services.AddScoped<
        IJwtTokenService,
        JwtTokenService>();

    builder.Services.AddScoped<
        IAuthTokenStorageService,
        BrowserAuthTokenStorageService>();

    builder.Services.AddScoped<
        JwtAuthenticationStateProvider>();

    builder.Services.AddScoped<
        AuthenticationStateProvider>(
        serviceProvider =>
            serviceProvider.GetRequiredService<
                JwtAuthenticationStateProvider>());

    builder.Services.AddScoped<
        IAuthBootstrapService,
        AuthBootstrapService>();

    builder.Services.AddScoped<
        IAuthSessionService,
        AuthSessionService>();
}

static void ConfigureDatabase(WebApplicationBuilder builder)
{
    builder.Services.Configure<DatabaseConnectionOptions>(
        builder.Configuration.GetSection(
            DatabaseConnectionOptions.SectionName));

    builder.Services.AddScoped<
        IUserDatabaseResolver,
        UserDatabaseResolver>();

    builder.Services.AddScoped<
        IDbConnectionFactory,
        MariaDbConnectionFactory>();

    builder.Services.AddScoped<
        IDapperExecutor,
        DapperExecutor>();

    builder.Services.AddScoped<
        IDatabaseTransactionRunner,
        DatabaseTransactionRunner>();
}

static void ConfigureSecurityAndIdentity(
    WebApplicationBuilder builder)
{
    builder.Services.Configure<RefreshTokenOptions>(
        builder.Configuration.GetSection(
            RefreshTokenOptions.SectionName));

    builder.Services.Configure<PasswordResetOptions>(
        builder.Configuration.GetSection(
            PasswordResetOptions.SectionName));

    builder.Services.Configure<GmailSmtpOptions>(
        builder.Configuration.GetSection(
            GmailSmtpOptions.SectionName));

    builder.Services.Configure<SmsProviderOptions>(
        builder.Configuration.GetSection(
            SmsProviderOptions.SectionName));

    builder.Services.AddScoped<
        ICurrentUserService,
        CurrentUserService>();

    builder.Services.AddScoped<
        IPasswordHashingService,
        PasswordHashingService>();

    builder.Services.AddScoped<
        IRefreshTokenService,
        RefreshTokenService>();

    builder.Services.AddScoped<
        IAuthenticationRepository,
        AuthenticationRepository>();

    builder.Services.AddScoped<
        IAuthenticationService,
        AuthenticationService>();

    builder.Services.AddScoped<
        IPasswordResetService,
        PasswordResetService>();

    builder.Services.AddScoped<
        IUserInvitationService,
        UserInvitationService>();

    builder.Services.AddSingleton<
        IEnvironmentBrandingService,
        EnvironmentBrandingService>();

    builder.Services.AddScoped<
        IEmailSender,
        GmailSmtpEmailSender>();

    builder.Services.AddHttpClient<
        ISmsSender,
        SmsSender>();

    builder.Services.AddScoped<
        IAuthNotificationService,
        AuthNotificationService>();

    builder.Services.AddScoped<PermissionHelper>();

    builder.Services.AddScoped<IOnlineUserActionRightsService, OnlineUserActionRightsService>();
    builder.Services.AddScoped<ISecurityScopeService, SecurityScopeService>();
}

static void ConfigureApplicationServices(WebApplicationBuilder builder)
{
    builder.Services.AddScoped<UserRepository>();
    builder.Services.AddScoped<ProjectRepository>();
    builder.Services.AddScoped<ResourceRepository>();
    builder.Services.AddScoped<TaskRepository>();
    builder.Services.AddScoped<Resourceallocationrepository>();
    builder.Services.AddScoped<Newprojectrepository>();
    builder.Services.AddScoped<Addnewresourcerepository>();
    builder.Services.AddScoped<Newtaskrepository>();
    builder.Services.AddScoped<Tasktimestamprepository>();
    builder.Services.AddScoped<Taskstatusrepository>();
    builder.Services.AddScoped<IWorkflowService, WorkflowService>();
    builder.Services.AddScoped<IPendingApprovalService, PendingApprovalService>();
    builder.Services.AddScoped<IResourceIdentityLinkService, ResourceIdentityLinkService>();
    builder.Services.AddScoped<IResourceOnboardingService, ResourceOnboardingService>();
    builder.Services.AddScoped<IResourceOnboardingApprovalService, ResourceOnboardingApprovalService>();
    builder.Services.AddScoped<IResourceOnboardingNotificationService, ResourceOnboardingNotificationService>();
    builder.Services.AddScoped<IResourceProvisioningService, ResourceProvisioningService>();
    builder.Services.AddScoped<IResourceScopeResolver, ResourceScopeResolver>();
    builder.Services.AddScoped<IChildResourceCreationRequestService, ChildResourceCreationRequestService>();
    builder.Services.AddScoped<IChildResourceCreationApprovalService, ChildResourceCreationApprovalService>();
    builder.Services.AddScoped<IResourceLifecycleWorkflowService, ResourceLifecycleWorkflowService>();
    builder.Services.AddScoped<IResourceLifecycleNotificationService, ResourceLifecycleNotificationService>();
    builder.Services.AddScoped<ITopBarNotificationService, TopBarNotificationService>();
    builder.Services.AddScoped<IProjectDashboardService, ProjectDashboardService>();
    builder.Services.AddScoped<IProjectNotificationService, ProjectNotificationService>();
    builder.Services.AddScoped<INotificationCenterRealtimeNotifier, NotificationCenterRealtimeNotifier>();
    builder.Services.AddScoped<IProjectContextService, ProjectContextService>();
    builder.Services.AddScoped<IProjectSwitchingService, ProjectSwitchingService>();
    builder.Services.AddScoped<ITaskManagementService, TaskManagementService>();
    builder.Services.AddScoped<ITaskBreakdownService, TaskBreakdownService>();
    builder.Services.AddScoped<IResourceAllocationLifecycleService, ResourceAllocationLifecycleService>();
    builder.Services.AddScoped<IResourceAllocationLifecycleNotificationService, ResourceAllocationLifecycleNotificationService>();
    builder.Services.AddScoped<IMilestoneRepository, MilestoneRepository>();
    builder.Services.AddScoped<IMilestoneService, MilestoneService>();
    builder.Services.AddScoped<IMilestoneWorkflowService, MilestoneWorkflowService>();
    builder.Services.AddScoped<IMilestoneWorkflowNotificationService, MilestoneWorkflowNotificationService>();
    builder.Services.AddExecutionAiCopilot(builder.Configuration);

}

static void ConfigureExecutionModule(WebApplicationBuilder builder)
{
    builder.Services.AddScoped<
        IExecutionStateMachine,
        ExecutionStateMachine>();

    builder.Services.AddScoped<
        IStartTaskReadinessEvaluator,
        StartTaskReadinessEvaluator>();

    builder.Services.AddScoped<
        ITaskExecutionRepository,
        TaskExecutionRepository>();

    builder.Services.AddScoped<
        ITaskExecutionService,
        TaskExecutionService>();

    builder.Services.AddScoped<
        ITaskExecutionQueryRepository,
        TaskExecutionQueryRepository>();

    builder.Services.AddScoped<
        ITaskExecutionQueryService,
        TaskExecutionQueryService>();

    builder.Services.AddTaskProgressExecution();
    builder.Services.AddTaskExecutionLifecycle();
    builder.Services.AddTaskCompletionApprovalWorkflow();

    builder.Services.AddExecutionIntegration(
        builder.Configuration);

    builder.Services.AddExecutionOutbox(
        builder.Configuration);

    builder.Services.AddExecutionPredictiveIntelligence(
        builder.Configuration);

    builder.Services
        .AddExecutionIntelligenceSmartHouseAdapters();

    builder.Services.AddExecutionGovernanceFoundation();
    builder.Services.AddExecutionOutboxOperations();
    builder.Services.AddExecutionGovernancePlatform();
    builder.Services.AddStage12ExecutionWorkspace();

    builder.Services.RemoveAll<
        ITaskCompletionVerificationCommandService>();

    builder.Services.AddScoped<
        ITaskCompletionVerificationCommandService,
        TaskCompletionApprovalCommandService>();

    builder.Services.RemoveAll<
        ITaskCompletionVerificationQueryRepository>();

    builder.Services.AddScoped<
        ITaskCompletionVerificationQueryRepository,
        TaskCompletionVerificationQueryRepository>();

    builder.Services.TryAddScoped<
        ITaskReopenApprovalQueryRepository,
        TaskReopenApprovalQueryRepository>();

}

static void ConfigureAiAssistant( WebApplicationBuilder builder)
{
    builder.Services.AddHttpClient<GeminiAssistantService>(
        client =>
        {
            client.Timeout = TimeSpan.FromSeconds(75);
        });

    builder.Services.AddScoped<IAiAssistantService>(
        serviceProvider =>
            serviceProvider.GetRequiredService<
                GeminiAssistantService>());

    builder.Services.AddHttpClient<
        IExecutionEventCopilotService,
        GeminiExecutionEventCopilotService>(
        client =>
        {
            client.Timeout = TimeSpan.FromSeconds(75);
        });
}

static void ConfigureHangfire(
    WebApplicationBuilder builder)
{
    var baseConnectionString =
        builder.Configuration.GetConnectionString(
            "DefaultConnection")
        ?? throw new InvalidOperationException(
            "DefaultConnection is missing.");

    var connectionStringBuilder =
        new MySqlConnectionStringBuilder(
            baseConnectionString)
        {
            ConnectionTimeout = 30,
            DefaultCommandTimeout = 120,
            Pooling = true
        };

    var hangfireConnectionString =
        connectionStringBuilder.ConnectionString;

    builder.Services.AddHangfire(configuration =>
    {
        configuration.UseSimpleAssemblyNameTypeSerializer();
        configuration.UseRecommendedSerializerSettings();

        configuration.UseStorage(
            new MySqlStorage(
                hangfireConnectionString,
                new MySqlStorageOptions
                {
                    TransactionIsolationLevel =
                        System.Transactions
                            .IsolationLevel
                            .ReadCommitted,

                    QueuePollInterval =
                        TimeSpan.FromSeconds(15),

                    JobExpirationCheckInterval =
                        TimeSpan.FromHours(1),

                    CountersAggregateInterval =
                        TimeSpan.FromMinutes(5),

                    TransactionTimeout =
                        TimeSpan.FromMinutes(2),

                    PrepareSchemaIfNecessary = true
                }));
    });

    builder.Services.AddHangfireServer(options =>
    {
        options.ServerName =
            $"SmartMinds-{Environment.MachineName}";

        options.WorkerCount =
            Math.Max(Environment.ProcessorCount, 5);

        options.Queues =
        [
            "critical",
            "notifications",
            "emails",
            "sms",
            "default"
        ];

        options.SchedulePollingInterval =
            TimeSpan.FromSeconds(30);

        options.ShutdownTimeout =
            TimeSpan.FromSeconds(30);
    });

    builder.Services.AddScoped<
        IBackgroundJobQueue,
        HangfireBackgroundJobQueue>();

    builder.Services.AddScoped<
        INotificationDeliveryJob,
        NotificationDeliveryJob>();
}

static async Task ValidateApplicationRegistrationsAsync(
    IServiceProvider rootServices)
{
    await using var scope =
        rootServices.CreateAsyncScope();

    var services = scope.ServiceProvider;

    ValidateExactlyOne<
        ITaskCompletionVerificationCommandService,
        TaskCompletionApprovalCommandService>(services);

    ValidateExactlyOne<
        ITaskCompletionVerificationQueryRepository,
        TaskCompletionVerificationQueryRepository>(services);

    _ = services.GetRequiredService<
        ITaskCompletionVerificationQueryService>();

    _ = services.GetRequiredService<
        ITaskCompletionWorkflowRepository>();

    _ = services.GetRequiredService<
        ITaskCompletionWorkflowCoordinator>();

    _ = services.GetRequiredService<
        IExecutionStateMachine>();

    _ = services.GetRequiredService<
        IStartTaskReadinessEvaluator>();

    _ = services.GetRequiredService<
        ITaskExecutionRepository>();

    _ = services.GetRequiredService<
        ITaskExecutionService>();

    _ = services.GetRequiredService<
        ITaskExecutionQueryRepository>();

    _ = services.GetRequiredService<
        ITaskExecutionQueryService>();

    _ = services.GetRequiredService<
        ITaskReopenWorkflowRepository>();

    _ = services.GetRequiredService<
        ITaskReopenWorkflowService>();

    _ = services.GetRequiredService<
        ITaskReopenQueryService>();

    _ = services.GetRequiredService<
        ITaskReopenApprovalQueryRepository>();

    _ = services.GetRequiredService<
        IExecutionEventRouter>();

    _ = services.GetRequiredService<
        IExecutionOutboxDispatcher>();

    _ = services.GetRequiredService<
        ExecutionHandlerLeaseHeartbeat>();

    _ = services.GetRequiredService<
        IExecutionWorkspaceAccessService>();

    _ = services.GetRequiredService<
        IStage12RealtimeCoordinator>();

    _ = services.GetRequiredService<
        IExecutionAiCopilotService>();

    _ = services.GetRequiredService<
        IExecutionAiEvidenceCollector>();

    _ = services.GetRequiredService<
        IExecutionRemediationPolicyService>();

    _ = services.GetRequiredService<
        IExecutionAiProvider>();

    _ = services.GetRequiredService<
        IExecutionAiAssessmentRepository>();
}
static void ValidateExactlyOne<TService, TImplementation>(IServiceProvider services) where TService : class where TImplementation : class, TService
{
    var registrations = services.GetServices<TService>().ToArray();
    if (registrations.Length != 1)
    {
        throw new InvalidOperationException(
            $"Exactly one {typeof(TService).Name} registration " +
            $"is required, but {registrations.Length} were found.");
    }

    var resolved = registrations[0];

    if (resolved is not TImplementation)
    {
        throw new InvalidOperationException(
            $"{typeof(TService).Name} must resolve to " +
            $"{typeof(TImplementation).Name}, but it resolved to " +
            $"{resolved.GetType().FullName}.");
    }
}

static async Task BootstrapApplicationAsync(
    IServiceProvider rootServices)
{
    await using (var scope = rootServices.CreateAsyncScope())
    {
        var bootstrap =
            scope.ServiceProvider.GetRequiredService<IAuthBootstrapService>();

        await bootstrap.EnsureDefaultAdminAsync();
    }

    await using (var scope = rootServices.CreateAsyncScope())
    {
        var userRepository =
            scope.ServiceProvider.GetRequiredService<UserRepository>();

        await userRepository.EnsureUsersTableExistsAsync();
    }
}

static void ConfigureHttpPipeline(WebApplication app)
{
    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Error");
        app.UseHsts();
    }

    app.UseHttpsRedirection();
    app.UseStaticFiles();

    app.UseRouting();

    app.UseAuthentication();
    app.UseAuthorization();

    var hangfireDashboardSecurity =
        app.Services
            .GetRequiredService<
                IOptions<HangfireDashboardSecurityOptions>>()
            .Value;

    if (hangfireDashboardSecurity.Enabled)
    {
        app.UseHangfireDashboard(
            "/hangfire",
            new DashboardOptions
            {
                Authorization =
                [
                    app.Services.GetRequiredService<
                        SmartHouseHangfireDashboardAuthorizationFilter>()
                ]
            });
    }

    app.MapHub<ExecutionRealtimeHub>("/execution-realtime-hub");
    app.MapHub<NotificationCenterHub>("/notification-center-hub");
    app.MapBlazorHub();
    app.MapFallbackToPage("/_Host");
}

static void LoadEnvironmentFile(string fileName, IConfigurationBuilder configurationBuilder)
{
    ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
    ArgumentNullException.ThrowIfNull(configurationBuilder);

    var fullPath =
        Path.Combine(AppContext.BaseDirectory, fileName);

    if (!File.Exists(fullPath))
    {
        fullPath = Path.Combine(
            Directory.GetCurrentDirectory(),
            fileName);
    }

    if (!File.Exists(fullPath))
        return;

    var values = new Dictionary<string, string?>(
        StringComparer.OrdinalIgnoreCase);

    foreach (var rawLine in File.ReadAllLines(fullPath))
    {
        var line = rawLine.Trim();

        if (string.IsNullOrWhiteSpace(line))
            continue;

        if (line.StartsWith(
                "#",
                StringComparison.Ordinal))
        {
            continue;
        }

        var separatorIndex = line.IndexOf('=');

        if (separatorIndex <= 0)
            continue;

        var key = line[..separatorIndex].Trim();

        var value =
            line[(separatorIndex + 1)..].Trim();

        if (value.Length >= 2)
        {
            var hasDoubleQuotes =
                value.StartsWith(
                    "\"",
                    StringComparison.Ordinal) &&
                value.EndsWith(
                    "\"",
                    StringComparison.Ordinal);

            var hasSingleQuotes =
                value.StartsWith(
                    "'",
                    StringComparison.Ordinal) &&
                value.EndsWith(
                    "'",
                    StringComparison.Ordinal);

            if (hasDoubleQuotes || hasSingleQuotes)
            {
                value = value[1..^1];
            }
        }

        if (!string.IsNullOrWhiteSpace(key))
        {
            values[key] = value;
        }
    }

    configurationBuilder.AddInMemoryCollection(values);
}