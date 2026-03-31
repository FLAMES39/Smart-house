using MySqlConnector;
using System.Data;
using Dapper;
using SmartHouse.Pages.Shared.Models;
using SmartHouse.Pages.PublicClass;
using SmartHouse.Pages.Projectinitialization.Tasks;



public class Newtaskrepository
    {
        private readonly string _connectionString;
		private readonly string SelectedProjectcode;
		private readonly PublicClass publicClassInstance = new();

		public Newtaskrepository(string connectionString)
        {
            _connectionString = connectionString;
			SelectedProjectcode = publicClassInstance.GetSelectedProjectcode();
		}

        private IDbConnection Connection => new MySqlConnection(_connectionString);

        public async Task SaveTaskAsync(NewtaskModel addtask)
        {
            using (var dbConnection = Connection)
            {
                string query = @"INSERT INTO Tasks
                             (id, name, parentid, baselineworkhrs, baselinecost,baselineduration,duration,predecessor,baselinestartdate,startdate,baselineenddate,enddate,priority, notes,status,projectid,progress,cost,work,tasktype)
                             VALUES (@ID, @Name, @ParentID, @BaselineWorkHrs, @BaselineCost,@BaselineDuration,@BaselineDuration,@predecessor,@BaselineStartDate,@BaselineStartDate,@BaselineEndDate,@BaselineEndDate,@Priority, @Notes, @Status, @ProjectCode,'0','0.00','0','Non-Fixed')";

                var parameters = new
                {
                    ID = addtask.ID,
                    Name = addtask.Name,
                    ParentID = string.IsNullOrWhiteSpace(addtask.ParentID) ? null : addtask.ParentID,
                    BaselineWorkHrs = addtask.BaselineWorkHrs,
                    BaselineCost = addtask.BaselineCost,
                    BaselineDuration = addtask.BaselineDuration,
                    predecessor = string.IsNullOrWhiteSpace(addtask.predecessor) ? null : addtask.predecessor,
                    BaselineStartDate = addtask.BaselineStartDate?.ToString("yyyy-MM-dd"),
					BaselineEndDate = addtask.BaselineEndDate?.ToString("yyyy-MM-dd"),
					Priority = addtask.Priority,
                    Notes = addtask.Notes,
                    Status = addtask.Status,
					ProjectCode  = SelectedProjectcode,
				};

                await dbConnection.ExecuteAsync(query, parameters);
            }
        }
        public async Task<IEnumerable<TaskIDModel>> FetchTaskListFromDatabaseAsync()
        {
            using (IDbConnection db = new MySqlConnection(_connectionString))
            {
                string sqlQuery = "select id, name, parentid FROM tasks where projectid=@ProjectCode";
			var result= await db.QueryAsync<TaskIDModel>(sqlQuery, new { ProjectCode = SelectedProjectcode});
            return result;
		}
        }
    }

