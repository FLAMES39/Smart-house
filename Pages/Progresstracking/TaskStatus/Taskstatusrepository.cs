using MySqlConnector;
using System.Data;
using Dapper;
using System.Collections.Generic;
using System.Threading.Tasks;
using SmartHouse.Pages.Progresstracking.TaskStatus;
using Syncfusion.ExcelExport;
using Dynamic;
using MySqlX.XDevAPI.Common;
using SmartHouse.Pages.PublicClass;
using Syncfusion.Blazor.Data;
using SmartHouse.Pages.Projectinitialization.Tasks;
using SmartHouse.Pages.Projectinitialization.Projects;
using SmartHouse.Pages.Projectinitialization.Resources;
using Google.Protobuf.WellKnownTypes;
using System.Collections;
using BootstrapBlazor.Components;


    public class Taskstatusrepository
    {
        private readonly string? _connectionString;
        private readonly string SelectedProjectcode;
        private readonly PublicClass publicClassInstance = new();

        public Taskstatusrepository(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection");
            SelectedProjectcode = publicClassInstance.GetSelectedProjectcode();
        }

        public async Task<IEnumerable<ResourceInfoModel>> GetAllResourcesAsync()
        {
            using (var connection = new MySqlConnection(_connectionString))
            {
                string sql = "SELECT resourceid as Id, resourcename as Name, maxunits as MaxUnit, role as 'Group', progress as progress FROM Resources";
                var result = await connection.QueryAsync<ResourceInfoModel>(sql);
                return result;
            }
        }

        public async Task<IEnumerable<ResourceInfoModel>> GetAllResAsync()
        {
            using (var connection = new MySqlConnection(_connectionString))
            {
                string sql = "SELECT resourceid as Id, resourcename as Name, maxunits as MaxUnit, role as 'Group', progress as progress FROM Resources";
                var result = await connection.QueryAsync<ResourceInfoModel>(sql);
                return result;
            }
        }

        public async Task<IEnumerable<AssignmentModel>> GetAllAssignmentsAsync()
        {
            using (var connection = new MySqlConnection(_connectionString))
            {
                string sql = "SELECT id, taskid, resourceid, Unit FROM Assignments where projectcode =  @ProjectCode";
                var result = await connection.QueryAsync<AssignmentModel>(sql, new { ProjectCode = SelectedProjectcode });
                return result;
            }
        }

        public async Task<IEnumerable<AssignmentModel>> GetAllAssAsync()
        {
            using (var connection = new MySqlConnection(_connectionString))
            {
                string sql = "SELECT id, taskid, resourceid, Unit FROM Assignments where projectcode =  @ProjectCode";
                var result = await connection.QueryAsync<AssignmentModel>(sql, new { ProjectCode = SelectedProjectcode });
                return result;
            }
        }

        // public async Task<IEnumerable<TaskInfodel>> GetTaskCollectionDynamicAsync()
        public async Task<IEnumerable<dynamic>> GetTaskCollectionDynamicAsync()

        {
            using (var connection = new MySqlConnection(_connectionString))
            {
                try
                {
                    await connection.OpenAsync(); // Ensure the connection is opened asynchronously

                    string query = @"
        SELECT 
            Id, Name, StartDate, EndDate,BaselineStartDate,BaselineEndDate, Work, Duration, Progress, 
            ParentId, Predecessor,tasktype,cost
        FROM 
            Tasks WHERE projectId = @ProjectCode ORDER BY Id";

                    var result = await connection.QueryAsync<TaskInfModel>(query, new { ProjectCode = SelectedProjectcode });
                    return result;
                }
                catch (Exception ex)
                {
                    throw;
                }
            }
        }

        public async Task<IEnumerable<dynamic>> GetTaskCollDynamicAsync()

        {
            using (var connection = new MySqlConnection(_connectionString))
            {
                try
                {
                    await connection.OpenAsync(); // Ensure the connection is opened asynchronously

                    string query = @"
        SELECT 
            Id, Name, StartDate, EndDate, Work, Duration, Progress, 
            ParentId, Predecessor,tasktype,cost
        FROM 
            Tasks WHERE projectId = @ProjectCode ORDER BY Id";

                    var result = await connection.QueryAsync<TaskInfModel>(query, new { ProjectCode = SelectedProjectcode });
                    return result;
                }
                catch (Exception ex)
                {
                    throw;
                }
            }
        }

        public async Task<IEnumerable<TaskInfModel>> GetTaskByIdAsync(int id)
        {
            using (var connection = new MySqlConnection(_connectionString))
            {
                string query = "SELECT * FROM Tasks WHERE Id = @Id and Id != 0 and projectid = @ProjectCode";
                var result = await connection.QueryAsync<TaskInfModel>(query, new { Id = id, ProjectCode = SelectedProjectcode });
                return result;
            }
        }

        public async Task<IEnumerable<AssignmentModel>> GetResourcesByTaskIdAsync(string taskId)
        {
            using (var connection = new MySqlConnection(_connectionString))
            {
                const string query = "SELECT taskid, resourceid FROM assignments WHERE TaskId = @TaskId and projectid = @ProjectCode";

                var result = await connection.QueryAsync<AssignmentModel>(query, new { TaskId = taskId, ProjectCode = SelectedProjectcode });
                return result ?? Enumerable.Empty<AssignmentModel>();
            }
        }

        public async Task TaskAllocationAsync(TaskInfModel task)
        {
            using (IDbConnection db = new MySqlConnection(_connectionString))
            {
                string sqlQuery = @"UPDATE Tasks 
                                SET Name = @Name, 
                                    StartDate = @StartDate, 
                                    EndDate = @EndDate, 
                                    Duration = @Duration, 
                                    Progress = @Progress, 
                                    Work = @Work,
                                    Tasktype = @Tasktype,
                                    Cost = @Cost,
                                    Predecessor=@Predecessor
                                WHERE Id = @Id and ProjectId= @ProjectCode";
                var parameters = new
                {
                    Name = task.Name,
                    StartDate = task.StartDate?.ToString("yyyy-MM-dd"),
                    EndDate = task.EndDate?.ToString("yyyy-MM-dd"),
                    Duration = task.Duration ?? (object)DBNull.Value,
                    Progress = task.Progress,
                    Work = task.Work ?? (object)DBNull.Value,
                    TaskType = task.TaskType,
                    Cost = task.Cost,
                    Predecessor = string.IsNullOrWhiteSpace(task.Predecessor) ? null : task.Predecessor,
                    ID = task.Id,
                    ProjectCode = SelectedProjectcode
                };

                await db.ExecuteAsync(sqlQuery, parameters);
            }
        }
        public async Task<bool> DeleteAssignmentAsync(int? taskId)
        {
            using (IDbConnection dbConnection = new MySqlConnection(_connectionString))
            {
                string deleteQuery = "DELETE FROM assignments WHERE ProjectCode = @ProjectCode and taskid=@taskid";

                var parameters = new { TaskId = taskId, ProjectCode = SelectedProjectcode };

                int rowsAffected = await dbConnection.ExecuteAsync(deleteQuery, parameters);

                return rowsAffected > 0;
            }
        }

        public async Task SaveAssignamentsAsync(List<ResourceAssignmentViewModel> addassignments, int? Selectedtaskid)
        {
            using (IDbConnection dbConnection = new MySqlConnection(_connectionString))
            {
                // Step 1: Get the highest existing AssignmentID
                string maxIdQuery = @"SELECT MAX(CAST(id AS UNSIGNED)) FROM assignments";
                int maxAssignmentId = await dbConnection.ExecuteScalarAsync<int?>(maxIdQuery) ?? 0;

                // Step 2: Generate new assignment IDs starting from max + 1
                var assignmentData = addassignments.Select((a, index) => new
                {
                    ProjectCode = SelectedProjectcode,
                    ID = (maxAssignmentId + index + 1).ToString(),
                    TaskID = Selectedtaskid,
                    ResourceID = a.ResourceId,
                    Unit = a.Unit
                });

                // Step 3: Insert the new assignments
                string insertQuery = @"INSERT INTO assignments
                               (projectcode, id, taskid, resourceid, unit)
                               VALUES (@ProjectCode, @ID, @TaskID, @ResourceID, @Unit)";

                await dbConnection.ExecuteAsync(insertQuery, assignmentData);
            }
        }

        public async Task<List<TaskInfModel>> GetChildTasksFromDatabaseAsync(string parentTaskId)
        {
            using var connection = new MySqlConnection(_connectionString); // make sure _connectionString is defined
            var query = "SELECT * FROM tasks WHERE ParentId = @ParentId";
            var result = await connection.QueryAsync<TaskInfModel>(query, new { ParentId = parentTaskId });
            return result.ToList();
        }

        public async Task<string?> GetParentId(string Id)
        {
            using var connection = new MySqlConnection(_connectionString);
            var query = "SELECT ParentId FROM tasks WHERE Id = @Id and ProjectID = @ProjectCode";
            return await connection.ExecuteScalarAsync<string?>(query, new { Id = Id, ProjectCode = SelectedProjectcode });
        }

    public async Task UpdateTaskInDatabaseAsync(TaskInfModel task)
        {
            using (IDbConnection db = new MySqlConnection(_connectionString))
            {
                string query = @"
        UPDATE tasks
        SET
            Work = @Work,
            Progress = @Progress,
            StartDate = @StartDate,
            EndDate = @EndDate,
            Duration = @Duration
        WHERE Id = @Id and ProjectID = @ProjectCode";

                var parameters = new
                {
                    Work = task.Work ?? (object)DBNull.Value,
                    Progress = task.Progress,
                    StartDate = task.StartDate?.ToString("yyyy-MM-dd"),
                    EndDate = task.EndDate?.ToString("yyyy-MM-dd"),
                    Duration = task.Duration ?? (object)DBNull.Value,
                    ID = task.Id,
                    ProjectCode = SelectedProjectcode
                };

                await db.ExecuteAsync(query, parameters);
            }
        }

    public async Task<string?> GetProjectProgress()
    {
        using var connection = new MySqlConnection(_connectionString);
        var sqlQuery = @"SELECT 
                     ROUND(COALESCE(SUM(Progress * Duration) / NULLIF(SUM(Duration), 0), 0), 2) AS Progress
                     FROM Tasks where ProjectId = @ProjectCode AND (parentid IS NULL OR parentid = '')";
        return await connection.ExecuteScalarAsync<string?>(sqlQuery, new { ProjectCode = SelectedProjectcode });
    }

    public async Task UpdateProjectProgressAsync(string? projectprogress)
    {
        using (IDbConnection db = new MySqlConnection(_connectionString))
        {
            string sqlQuery = @"UPDATE Projects 
                                SET Progress = @Progress 
                                WHERE ProjectId = @ProjectCode";
            var parameters = new
            {
                Progress = projectprogress,
                ProjectCode = SelectedProjectcode
            };
            await db.ExecuteAsync(sqlQuery, parameters);
        }
    }

    public async Task InsertTaskProgressTimestampAsync(TaskInfModel task, string? projectprogress)
    {
        using (IDbConnection dbConnection = new MySqlConnection(_connectionString))
        {
            string insertQuery = @"INSERT INTO taskprogresstimestamp
                            (projectid, taskid, parentid, progress, Projectprogress, status, work, Startdate, 
                            EndDate, Duration, timestamp)
                            VALUES  (@ProjectId, @TaskId, @ParentId, @Progress, @Projectprogress, @Status, @Work, 
                                    @StartDate, @EndDate, @Duration, @Timestamp)";
            var parameters = new
            { 
                ProjectId = SelectedProjectcode,
                TaskId = task.Id.ToString(),
                ParentId = task.ParentId ?? (object)DBNull.Value,
                Progress = task.Progress,
                Projectprogress = projectprogress,
                Status = task.TaskType ?? "Updated",
                Work = task.Work?.ToString(),
                Startdate = task.StartDate?.ToString("yyyy-MM-dd"),
                Enddate = task.EndDate?.ToString("yyyy-MM-dd"),
                Duration = task.Duration?.ToString(),
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            };

            await dbConnection.ExecuteAsync(insertQuery, parameters);
        }
    }
}

