//using Dapper;
//using MySqlConnector;
//using Mysqlx.Crud;
//using SmartHouse.Modules.Security.Database.Interface;
//using SmartHouse.Pages.Projectinitialization.Projects;
//using SmartHouse.Pages.Shared.Models;
//using System.Data;
//using System.Threading.Tasks;

//public class Newprojectrepository
//{
//    private readonly string _connectionString;

//    public Newprojectrepository(string connectionString)
//    {
//        _connectionString = connectionString;
//    }

//    private IDbConnection Connection => new MySqlConnection(_connectionString);

//    public async Task SaveProjectAsync(ProjectDetails addproject)
//    {
//        using (var dbConnection = Connection)
//        {
//            string query = @"INSERT INTO projects
//                             (projectid, projectname, projectdescription, startdate, enddate, projectbudget, location, contactname, contactemail, phoneno, status, progress,contactid,role,company,notes)
//                             VALUES (@ProjectID, @ProjectName, @ProjectDescription, @StartDate, @EndDate, @BudgetAmount, @Location, @Name, @EmailID, @PhoneNumber, 'Inactive', 0,@ContactId,@Role,@Company,@Notes)";

//            var parameters = new
//            {
//                ProjectID = addproject.ProjectID,
//                ProjectName = addproject.ProjectName,
//                ProjectDescription = addproject.ProjectDescription,
//                StartDate = addproject.StartDate?.ToString("yyyy-MM-dd"),
//                EndDate = addproject.EndDate?.ToString("yyyy-MM-dd"),
//                BudgetAmount = addproject.BudgetAmount,
//                Location = addproject.Location,
//                Name = addproject.Name,
//                EmailID = addproject.EmailID,
//                PhoneNumber = addproject.PhoneNumber,
//                ContactId=addproject.ContactId,
//                Role=addproject.Role,
//                Company=addproject.Company,
//                Notes=addproject.Notes
//            };

//            await dbConnection.ExecuteAsync(query, parameters);
//        }
//    }

//    public async Task<IEnumerable<ProjectIDModel>> FetchProjectListFromDatabaseAsync()
//    {
//        using (IDbConnection db = new MySqlConnection(_connectionString))
//        {
//            string sqlQuery = "select projectid, projectname FROM projects";
//            var result = await db.QueryAsync<ProjectIDModel>(sqlQuery);
//            return result;
//        }
//    }
//}

using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Pages.Projectinitialization.Projects;
using SmartHouse.Pages.Shared.Models;

public sealed class Newprojectrepository
{
    private readonly IDapperExecutor _db;

    public Newprojectrepository(IDapperExecutor db)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
    }

    public async Task SaveProjectAsync(ProjectDetails addproject,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(addproject);

        const string sql = """
            INSERT INTO projects
            (
                projectid,
                projectname,
                projectdescription,
                startdate,
                enddate,
                projectbudget,
                location,
                contactname,
                contactemail,
                phoneno,
                status,
                progress,
                contactid,
                role,
                company,
                notes
            )
            VALUES
            (
                @ProjectID,
                @ProjectName,
                @ProjectDescription,
                @StartDate,
                @EndDate,
                @BudgetAmount,
                @Location,
                @Name,
                @EmailID,
                @PhoneNumber,
                'Inactive',
                0,
                @ContactId,
                @Role,
                @Company,
                @Notes
            );
            """;

        await _db.ExecuteAsync(sql, new
        {
            addproject.ProjectID,
            addproject.ProjectName,
            addproject.ProjectDescription,
            StartDate = addproject.StartDate?.ToString("yyyy-MM-dd"),
            EndDate = addproject.EndDate?.ToString("yyyy-MM-dd"),
            addproject.BudgetAmount,
            addproject.Location,
            addproject.Name,
            addproject.EmailID,
            addproject.PhoneNumber,
            addproject.ContactId,
            addproject.Role,
            addproject.Company,
            addproject.Notes
        }, cancellationToken: cancellationToken);
    }

    public async Task<IEnumerable<ProjectIDModel>> FetchProjectListFromDatabaseAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                projectid,
                projectname
            FROM projects
            ORDER BY projectid;
            """;

        return await _db.QueryAsync<ProjectIDModel>(
            sql,
            new { },
            cancellationToken: cancellationToken);
    }
}