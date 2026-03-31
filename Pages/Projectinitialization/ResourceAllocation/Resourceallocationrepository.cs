using MySqlConnector;
using Dapper;
using System.Collections.Generic;
using System.Threading.Tasks;
using SmartHouse.Pages.Projectinitialization.ResourceAllocation;
using static SmartHouse.Pages.Projectinitialization.ResourceAllocation.Resourceallocation;
using System.Data;
using Syncfusion.ExcelExport;
using Dynamic;
using MySqlX.XDevAPI.Common;
using SmartHouse.Pages.PublicClass;
using Syncfusion.Blazor.Data;
using SmartHouse.Pages.Projectinitialization.Tasks;
using SmartHouse.Pages.Projectinitialization.Projects;
using SmartHouse.Pages.Projectinitialization.Resources;
using SmartHouse.Pages.Projectinitialization.ResourceAllocation;
using SmartHouse.Pages.Progresstracking.Milestones;
using Google.Protobuf.WellKnownTypes;


public class Resourceallocationrepository
{
	private readonly string ? _connectionString;
	private readonly string SelectedProjectcode;
	private readonly PublicClass publicClassInstance = new();

	public Resourceallocationrepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection");
		SelectedProjectcode = publicClassInstance.GetSelectedProjectcode();
	}

    public async Task<IEnumerable<ResourceInfoModel>> GetAllResourcesAsync()
    {
        using (var connection = new MySqlConnection(_connectionString))
        {
            string sql = "SELECT resourceid as Id, resourcename as Name, maxunits as MaxUnit, role as 'Group', progress as progress FROM Resources";
            var result =await connection.QueryAsync<ResourceInfoModel>(sql);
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
			var result= await connection.QueryAsync<AssignmentModel>(sql, new { ProjectCode = SelectedProjectcode });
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

    // public async Task<IEnumerable<TaskInfoModel>> GetTaskCollectionDynamicAsync()
    public async Task<IEnumerable<dynamic>> GetTaskCollectionDynamicAsync()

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

            var result = await connection.QueryAsync<TaskInfoModel>(query, new { ProjectCode = SelectedProjectcode });
				return result;
			}
			catch (Exception ex)
			{
				Console.WriteLine($"Error fetching tasks: {ex.Message}");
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

                var result = await connection.QueryAsync<TaskInfoModel>(query, new { ProjectCode = SelectedProjectcode });
                return result;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Error fetching tasks: {ex.Message}");
                throw;
            }
        }
    }

    public async Task<IEnumerable<TaskInfoModel>> GetTaskByIdAsync(int? id)
    {
        using (var connection = new MySqlConnection(_connectionString))
        {
            string query = "SELECT * FROM Tasks WHERE Id = @Id and Id != 0 and projectid = @ProjectCode";
            var result = await connection.QueryAsync<TaskInfoModel>(query, new { Id = id, ProjectCode = SelectedProjectcode });
            return result;
        }
    }

    // Wrapper method for single task
    public async Task<TaskInfoModel?> GetSingleTaskByIdAsync(int id)
    {
        var tasks = await GetTaskByIdAsync(id);
        return tasks.FirstOrDefault();
    }


    public async Task<IEnumerable<AssignmentModel>> GetResourcesByTaskIdAsync(string taskId)
	{
		using (var connection = new MySqlConnection(_connectionString))
		{
			const string query = "SELECT taskid, resourceid FROM assignments WHERE TaskId = @TaskId and projectid = @ProjectCode";

			var result = await connection.QueryAsync<AssignmentModel>(query, new { TaskId = taskId, ProjectCode = SelectedProjectcode});
			return result ?? Enumerable.Empty<AssignmentModel>();
		}
	}

	public async Task TaskAllocationAsync(TaskInfoModel task)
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
                ID=task.Id,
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

    public async Task<List<TaskInfoModel>> GetChildTasksFromDatabaseAsync(string parentTaskId)
    {
        using var connection = new MySqlConnection(_connectionString); // make sure _connectionString is defined
        var query = "SELECT * FROM tasks WHERE ParentId = @ParentId and ProjectID = @ProjectCode";
        var result = await connection.QueryAsync<TaskInfoModel>(query, new { ParentId = parentTaskId, ProjectCode = SelectedProjectcode });
        return result.ToList();
    }

    public async Task<string?> GetParentId(string Id)
    {
        using var connection = new MySqlConnection(_connectionString);
        var query = "SELECT ParentId FROM tasks WHERE Id = @Id and ProjectID = @ProjectCode";
        return await connection.ExecuteScalarAsync<string?>(query, new { Id = Id, ProjectCode = SelectedProjectcode });
    }

    public async Task UpdateTaskInDatabaseAsync(TaskInfoModel task)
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

    public async Task UpdateTaskDatesAsync(TaskInfoModel task)
    {
        using (var connection = new MySqlConnection(_connectionString))
        {
            string query = @"UPDATE Tasks
                         SET StartDate = @StartDate,
                             EndDate = @EndDate,
                             Duration = @Duration
                         WHERE Id = @Id AND ProjectId = @ProjectCode";

            await connection.ExecuteAsync(query, new
            {
                task.StartDate,
                task.EndDate,
                task.Duration,
                task.Id,
                task.ProjectCode
            });
        }
    }

    public async Task<TaskInfoModel?> GetParentTaskAsync(int? taskId)
    {
        using var connection = new MySqlConnection(_connectionString);

        var sql = @"
        SELECT t.*
        FROM Tasks t
        INNER JOIN Tasks c ON c.ParentId = t.Id
        WHERE c.Id = @TaskId and c.ProjectId = @ProjectCode
        LIMIT 1;";

        return await connection.QueryFirstOrDefaultAsync<TaskInfoModel>(sql, new { TaskId = taskId, ProjectCode = SelectedProjectcode });
    }

    public async Task<IEnumerable<TaskInfoModel>> GetChildTasksAsync(int? parentId)
    {
        using var connection = new MySqlConnection(_connectionString);

        var sql = "SELECT * FROM Tasks WHERE ParentId = @ParentId and ProjectId = @ProjectCode;";

        return await connection.QueryAsync<TaskInfoModel>(sql, new { ParentId = parentId, ProjectCode = SelectedProjectcode });
    }

    // Get successors of a given task (searches Predecessor column in tasks table)
    public async Task<IEnumerable<TaskInfoModel>> GetSuccessorTasksAsync(string predecessorId, string projectCode)
    {
        using var connection = new MySqlConnection(_connectionString);

        // Find tasks whose Predecessor string contains the given predecessorId
        string query = @"
        SELECT *
        FROM tasks
        WHERE ProjectId = @ProjectCode
          AND Predecessor LIKE CONCAT('%', @PredecessorId, '%')";

        return await connection.QueryAsync<TaskInfoModel>(
            query, new { PredecessorId = predecessorId, ProjectCode = projectCode });
    }

    // Get dependency metadata for a specific successor (parse Predecessor string)
    public async Task<(string DependencyType, int Lag)?> GetDependencyAsync(int? successorId, string predecessorId)
    {
        using var connection = new MySqlConnection(_connectionString);

        string query = @"
        SELECT Predecessor
        FROM tasks
        WHERE Id = @Id and ProjectId = @ProjectCode";

        var predecessorString = await connection.QueryFirstOrDefaultAsync<string>(
            query, new { Id = successorId, ProjectCode = SelectedProjectcode });

        if (string.IsNullOrWhiteSpace(predecessorString))
            return null;

        // Example Predecessor string: "18FS+1, 20SS-2"
        var dependencies = predecessorString.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var dep in dependencies)
        {
            // Match format like "18FS+1"
            // PredecessorId = digits before dependency type
            // DependencyType = FS, SS, FF, SF
            // Lag = optional +n or -n
            var match = System.Text.RegularExpressions.Regex.Match(dep.Trim(), @"^(?<id>\d+)(?<type>FS|SS|FF|SF)(?<lag>[+-]\d+)?$");

            if (match.Success && match.Groups["id"].Value == predecessorId)
            {
                string dependencyType = match.Groups["type"].Value;
                int lag = 0;
                if (match.Groups["lag"].Success)
                    int.TryParse(match.Groups["lag"].Value, out lag);

                return (dependencyType, lag);
            }
        }

        return null;
    }



}













