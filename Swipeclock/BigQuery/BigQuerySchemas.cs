using Google.Apis.Bigquery.v2.Data;
using Google.Cloud.BigQuery.V2;

public static class BigQuerySchemas
{
    private static TableSchemaBuilder CreateBaseSchema()
    {
        return new TableSchemaBuilder
        {
            {
                "SiteId",
                BigQueryDbType.String,
                BigQueryFieldMode.Required
            },
            {
                "SnapshotAtUtc",
                BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required
            }
        };
    }

    public static TableSchema Groups()
    {
        var schema = CreateBaseSchema();

        schema.Add(
            nameof(Group.Name),
            BigQueryDbType.String,
            BigQueryFieldMode.Nullable);

        return schema.Build();
    }


    public static TableSchema Rules()
    {
        var schema = CreateBaseSchema();

        schema.Add(nameof(Rule.Name), BigQueryDbType.String);
        schema.Add(nameof(Rule.Description), BigQueryDbType.String);
        schema.Add(nameof(Rule.Category), BigQueryDbType.String);
        schema.Add(nameof(Rule.Status), BigQueryDbType.String);
        schema.Add(nameof(Rule.EmpSelectorConfiguration), BigQueryDbType.String);
        schema.Add(nameof(Rule.EnableOnOrAfterDate), BigQueryDbType.Date);
        schema.Add(nameof(Rule.ConfigPageTitle), BigQueryDbType.String);
        schema.Add(nameof(Rule.XmlConfiguration), BigQueryDbType.Json);

        return schema.Build();
    }


    public static TableSchema Logins()
    {
        var schema = CreateBaseSchema();

        schema.Add(nameof(Login.LoginName), BigQueryDbType.String);
        schema.Add(nameof(Login.FirstName), BigQueryDbType.String);
        schema.Add(nameof(Login.LastName), BigQueryDbType.String);
        schema.Add(nameof(Login.Phone), BigQueryDbType.String);
        schema.Add(nameof(Login.Email), BigQueryDbType.String);
        schema.Add(nameof(Login.Guid), BigQueryDbType.String);
        schema.Add(nameof(Login.SiteNumber), BigQueryDbType.String);
        schema.Add(nameof(Login.SiteName), BigQueryDbType.String);
        schema.Add(nameof(Login.AccountType), BigQueryDbType.String);
        schema.Add(nameof(Login.AccountTypeNumber), BigQueryDbType.Int64);
        schema.Add(nameof(Login.HasLinkedEmployee), BigQueryDbType.Bool);

        return schema.Build();
    }


    public static TableSchema Employees()
    {
        var schema = CreateBaseSchema();

        schema.Add(nameof(Employee.RecordNumber), BigQueryDbType.Int64);
        schema.Add(nameof(Employee.EmployeeCode), BigQueryDbType.String);
        schema.Add(nameof(Employee.FirstName), BigQueryDbType.String);
        schema.Add(nameof(Employee.MiddleName), BigQueryDbType.String);
        schema.Add(nameof(Employee.LastName), BigQueryDbType.String);
        schema.Add(nameof(Employee.Designation), BigQueryDbType.String);
        schema.Add(nameof(Employee.Phone), BigQueryDbType.String);
        schema.Add(nameof(Employee.Email), BigQueryDbType.String);

        schema.Add(nameof(Employee.StartDate), BigQueryDbType.Date);
        schema.Add(nameof(Employee.EndDate), BigQueryDbType.Date);

        schema.Add(nameof(Employee.ExportBlock), BigQueryDbType.Bool);
        schema.Add(nameof(Employee.WebClockEnabled), BigQueryDbType.Bool);
        schema.Add(nameof(Employee.EnforceSchedule), BigQueryDbType.Bool);

        schema.Add(nameof(Employee.Name2), BigQueryDbType.String);

        schema.Add(nameof(Employee.MobilePunchEnabled), BigQueryDbType.Bool);
        schema.Add(nameof(Employee.MobileEnabled), BigQueryDbType.Bool);

        schema.Add(nameof(Employee.EmployeeGuid), BigQueryDbType.String);

        // Groups - variable JSON structure
        schema.Add(nameof(Employee.Groups), BigQueryDbType.Json);

        // Identifiers - repeated nested records
        var identifierSchema = new TableSchemaBuilder
        {
            { nameof(EmployeeIdentifier.Id), BigQueryDbType.String }
        };

        schema.Add(
            nameof(Employee.Identifiers),
            identifierSchema,
            BigQueryFieldMode.Repeated);

        // LoginInfo - single nested record
        var loginInfoSchema = new TableSchemaBuilder
        {
            { nameof(EmployeeLoginInfo.LoginGuid), BigQueryDbType.String },
            { nameof(EmployeeLoginInfo.UnifiedLoginEnabled), BigQueryDbType.Bool }
        };

        schema.Add(
            nameof(Employee.LoginInfo),
            loginInfoSchema,
            BigQueryFieldMode.Nullable);

        // States - repeated nested records
        var stateSchema = new TableSchemaBuilder
        {
            { nameof(EmployeeState.EffectiveDate), BigQueryDbType.Date },
            { nameof(EmployeeState.Variables), BigQueryDbType.Json }
        };

        schema.Add(
            nameof(Employee.States),
            stateSchema,
            BigQueryFieldMode.Repeated);

        return schema.Build();
    }
}