using MySqlConnector;
using System.Data;
using Dapper;
using SmartHouse.Pages.Progresstracking.Milestones;
using System.Collections.Generic;
using System.Threading.Tasks;
using Syncfusion.ExcelExport;
using Dynamic;
using MySqlX.XDevAPI.Common;
using SmartHouse.Pages.PublicClass;
using Syncfusion.Blazor.Data;
using System.Collections;
using BootstrapBlazor.Components;
    
    public class Tasktimestamprepository
    {
    private readonly string? _connectionString;
    private readonly string SelectedProjectcode;
    private readonly PublicClass publicClassInstance = new();

    public Tasktimestamprepository(IConfiguration configuration)
    {
        _connectionString = configuration.GetConnectionString("DefaultConnection");
        SelectedProjectcode = publicClassInstance.GetSelectedProjectcode();
    }
    public async Task<IEnumerable<TasktstampModel>> GetTasksAsync()
    {
        using var connection = new MySqlConnection(_connectionString);

        string sql = @"
        SELECT 
            taskprogresstimestamp.autonumber, 
            taskprogresstimestamp.projectid, 
            taskprogresstimestamp.taskid,
            tasks.name,
            taskprogresstimestamp.parentid, 
            taskprogresstimestamp.progress, 
            taskprogresstimestamp.projectprogress, 
            taskprogresstimestamp.status, 
            taskprogresstimestamp.work, 
            taskprogresstimestamp.startdate, 
            taskprogresstimestamp.enddate, 
            taskprogresstimestamp.duration, 
            taskprogresstimestamp.timestamp,
            resources.resourceid,
            resources.resourcename
        FROM taskprogresstimestamp 
        INNER JOIN tasks ON taskprogresstimestamp.taskid = tasks.id
        LEFT JOIN assignments ON assignments.taskid = tasks.id
        LEFT JOIN resources ON resources.resourceid = assignments.resourceid
        WHERE taskprogresstimestamp.projectid = @ProjectCode";

        var result = await connection.QueryAsync<TasktstampModel>(sql, new { ProjectCode = SelectedProjectcode });
        return result;
    }
}







