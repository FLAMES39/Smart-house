using System.Data;
using Dapper;
using MySqlConnector;
using SmartHouse.Pages.PublicClass;
using SmartHouse.Pages.Projectinitialization.Tasks;
using SmartHouse.Pages.Projectinitialization.Projects;

public class TaskRepository
{

		private readonly string _connectionString;
    	private readonly string SelectedProjectcode;
    	private readonly PublicClass publicClassInstance = new();

	public TaskRepository(IConfiguration configuration)
		{
			_connectionString = configuration.GetConnectionString("DefaultConnection");
	    	SelectedProjectcode = publicClassInstance.GetSelectedProjectcode();
	}

    public async Task<IEnumerable<TaskModel>> GetTasksAsync(string status = null)
    {
        using (IDbConnection db = new MySqlConnection(_connectionString))
        {
            var sqlQuery = "SELECT * FROM Tasks WHERE projectid = @ProjectCode";

            if (!string.IsNullOrEmpty(status) && status != "All")
            {
                sqlQuery += " AND Status = @Status";
            }

            sqlQuery += " ORDER BY Id";

            return await db.QueryAsync<TaskModel>(sqlQuery, new { Status = status, ProjectCode = SelectedProjectcode });
        }
    }

    public async Task UpdateTaskAsync(TaskModel task)
		{
			using (IDbConnection db = new MySqlConnection(_connectionString))
			{
				// Calculate Baseline Duration
				int? baselineDuration = null;
				if (task.BaselineStartDate.HasValue && task.BaselineEndDate.HasValue)
				{
					baselineDuration = ((int)(task.BaselineEndDate.Value - task.BaselineStartDate.Value).TotalDays)+1;
				}
				string sqlQuery = @"
            UPDATE Tasks
            SET 
                Name = @Name, 
                ParentId = @ParentId, 
                BaselineStartDate = @BaselineStartDate,               
                BaselineEndDate = @BaselineEndDate,
                BaselineCost = @BaselineCost,
                Status = @Status, 
                Priority = @Priority,
                BaselineDuration = @BaselineDuration
            WHERE Id = @Id and projectid=@ProjectCode";

			// Ensure nulls are handled properly
			var parameters = new
			{
				task.Name,
                ParentID = string.IsNullOrWhiteSpace(task.Parentid) ? null : task.Parentid,
                BaselineStartDate = task.BaselineStartDate?.ToString("yyyy-MM-dd"),
				BaselineEndDate = task.BaselineEndDate?.ToString("yyyy-MM-dd"),
				BaselineCost = task.BaselineCost,
                //Predecessor = string.IsNullOrWhiteSpace(task.Predecessor) ? null : task.Predecessor,
                task.Status,
				task.Priority,
				BaselineDuration = baselineDuration ?? (object)DBNull.Value,
                task.Id,
				ProjectCode = SelectedProjectcode
            };

            await db.ExecuteAsync(sqlQuery, parameters);
			}
		}
		public async Task<bool> DeleteTaskAsync(string taskId)
		{
			using (IDbConnection dbConnection = new MySqlConnection(_connectionString))
			{
				string deleteQuery = "DELETE FROM tasks WHERE Id = @Id and projectid=@Projectcode";

				var parameters = new { Id = taskId, ProjectCode = SelectedProjectcode };

				int rowsAffected = await dbConnection.ExecuteAsync(deleteQuery, parameters);

				return rowsAffected > 0;
			}
		}

	}

