using MudBlazor.Services;
using SmartHouse.Pages.Users;
using Syncfusion.Blazor;
using SmartHouse.Pages.Projectinitialization.Projects;
using SmartHouse.Pages.Projectinitialization.Resources;
using SmartHouse.Pages.Projectinitialization.Tasks;
using SmartHouse.Pages.Dashboard;
using SmartHouse.Pages.Progresstracking.Milestones;
var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddMudServices();
builder.Services.AddRazorPages();
builder.Services.AddServerSideBlazor();
builder.Services.AddBootstrapBlazor();
Syncfusion.Licensing.SyncfusionLicenseProvider.RegisterLicense("Ngo9BigBOggjHTQxAR8/V1JFaF5cXGRCf1FpRmJGdld5fUVHYVZUTXxaS00DNHVRdkdmWH9ednVURGBdUUN1VkpWYEg=");
builder.Services.AddSyncfusionBlazor();                         
builder.Services.AddSingleton<UserRepository>();
builder.Services.AddTransient<ProjectRepository>();
builder.Services.AddTransient<ResourceRepository>();
builder.Services.AddTransient<TaskRepository>();
builder.Services.AddTransient<Resourceallocationrepository>();
builder.Services.AddTransient<Taskstatusrepository>();
builder.Services.AddTransient <Tasktimestamprepository>();
builder.Services.AddTransient(sp =>new Newprojectrepository(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddTransient(sp =>new Addnewresourcerepository(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddTransient(sp =>new Newtaskrepository(builder.Configuration.GetConnectionString("DefaultConnection")));



var app = builder.Build();

// Ensure Users table exists
using (var scope = app.Services.CreateScope())
{
    var userRepository = scope.ServiceProvider.GetRequiredService<UserRepository>();
    await userRepository.EnsureUsersTableExistsAsync();
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Error");
}


app.UseStaticFiles();

app.UseRouting();

app.MapBlazorHub();
app.MapFallbackToPage("/_Host");

app.Run();

