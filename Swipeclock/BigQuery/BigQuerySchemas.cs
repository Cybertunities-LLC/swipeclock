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
            },
            {
                "RunId",
                BigQueryDbType.String,
                BigQueryFieldMode.Nullable
            },
            {
                "CapturedAtUtc",
                BigQueryDbType.Timestamp,
                BigQueryFieldMode.Nullable
            }
        };
    }


    // =========================================================
    // GROUPS
    // =========================================================

    public static TableSchema Groups()
    {
        var schema = CreateBaseSchema();

        schema.Add(
            nameof(Group.Name),
            BigQueryDbType.String,
            BigQueryFieldMode.Nullable);

        return schema.Build();
    }


    // =========================================================
    // RULES
    // =========================================================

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


    // =========================================================
// INTEGRATED SCHEDULING RULES
// =========================================================

    public static TableSchema IntegratedSchedulingRules()
    {
        var schema = CreateBaseSchema();

        // Preserve the complete scheduling configuration.
        schema.Add("Configuration", BigQueryDbType.Json);

        return schema.Build();
    }

    // =========================================================
// OPTIONAL SWIPECLOCK API RESPONSES
// =========================================================

    public static TableSchema OptionalApiResponses()
    {
        var schema = CreateBaseSchema();

        schema.Add("Endpoint", BigQueryDbType.String);
        schema.Add("RequestParameters", BigQueryDbType.Json);
        schema.Add("ResponseData", BigQueryDbType.Json);

        schema.Add("PageNumber", BigQueryDbType.Int64);
        schema.Add("RecordCount", BigQueryDbType.Int64);

        return schema.Build();
    }

    // =========================================================
    // LOGINS
    // =========================================================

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


    // =========================================================
    // EMPLOYEES
    // =========================================================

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
            {
                nameof(EmployeeIdentifier.Id),
                BigQueryDbType.String
            }
        };

        schema.Add(
            nameof(Employee.Identifiers),
            identifierSchema,
            BigQueryFieldMode.Repeated);

        // LoginInfo - single nested record
        var loginInfoSchema = new TableSchemaBuilder
        {
            {
                nameof(EmployeeLoginInfo.LoginGuid),
                BigQueryDbType.String
            },
            {
                nameof(EmployeeLoginInfo.UnifiedLoginEnabled),
                BigQueryDbType.Bool
            }
        };

        schema.Add(
            nameof(Employee.LoginInfo),
            loginInfoSchema,
            BigQueryFieldMode.Nullable);

        // States - repeated nested records
        var stateSchema = new TableSchemaBuilder
        {
            {
                nameof(EmployeeState.EffectiveDate),
                BigQueryDbType.Date
            },
            {
                nameof(EmployeeState.Variables),
                BigQueryDbType.Json
            }
        };

        schema.Add(
            nameof(Employee.States),
            stateSchema,
            BigQueryFieldMode.Repeated);

        return schema.Build();
    }


    // =========================================================
    // TIMECARDS - EXPANDED SCHEMA
    // =========================================================

    public static TableSchema Timecards()
    {
        var schema = CreateBaseSchema();

        // -----------------------------------------------------
        // EXISTING EMPLOYEE IDENTIFIERS
        // -----------------------------------------------------

        schema.Add("EmployeeUniqueId", BigQueryDbType.Int64);
        schema.Add("EmployeeCode", BigQueryDbType.String);

        // -----------------------------------------------------
        // EXISTING PAY PERIOD INFORMATION
        // -----------------------------------------------------

        schema.Add("PayPeriodBeginDate", BigQueryDbType.Date);
        schema.Add("PayPeriodEndDate", BigQueryDbType.Date);

        // -----------------------------------------------------
        // EXISTING JSON COLUMNS
        // -----------------------------------------------------

        schema.Add(nameof(Timecard.Employee), BigQueryDbType.Json);
        schema.Add(nameof(Timecard.Approvals), BigQueryDbType.Json);
        schema.Add(nameof(Timecard.Summary), BigQueryDbType.Json);
        schema.Add(nameof(Timecard.Dates), BigQueryDbType.Json);
        schema.Add(nameof(Timecard.Notifications), BigQueryDbType.Json);

        // -----------------------------------------------------
        // EXPANDED EMPLOYEE INFORMATION
        // -----------------------------------------------------

        schema.Add("EmployeeFirstName", BigQueryDbType.String);
        schema.Add("EmployeeMiddleName", BigQueryDbType.String);
        schema.Add("EmployeeLastName", BigQueryDbType.String);

        schema.Add("EmployeeRevisionId", BigQueryDbType.Int64);

        schema.Add("EmployeeDesignation", BigQueryDbType.String);

        schema.Add("EmployeeStartDate", BigQueryDbType.Date);
        schema.Add("EmployeeEndDate", BigQueryDbType.Date);

        schema.Add("EmployeeSupervisor", BigQueryDbType.String);

        schema.Add("EmployeeEnforceSchedule", BigQueryDbType.Bool);
        schema.Add("EmployeeWebClockEnabled", BigQueryDbType.Bool);

        schema.Add(
            "EmployeeClockNumbers",
            BigQueryDbType.String,
            BigQueryFieldMode.Repeated);

        // -----------------------------------------------------
        // EMPLOYEE APPROVAL STATUS
        // -----------------------------------------------------

        schema.Add("EmployeeApprovalLacking", BigQueryDbType.Bool);
        schema.Add("EmployeeApprovalValid", BigQueryDbType.Bool);
        schema.Add("EmployeeApprovalWasInvalidated", BigQueryDbType.Bool);
        schema.Add("EmployeeApprovalsEnabled", BigQueryDbType.Bool);

        // -----------------------------------------------------
        // SUPERVISOR APPROVAL STATUS
        // -----------------------------------------------------

        schema.Add("SupervisorApprovalLacking", BigQueryDbType.Bool);
        schema.Add("SupervisorApprovalValid", BigQueryDbType.Bool);
        schema.Add("SupervisorApprovalWasInvalidated", BigQueryDbType.Bool);
        schema.Add("SupervisorApprovalsEnabled", BigQueryDbType.Bool);
        schema.Add("SupervisorCanApproveTimeCard", BigQueryDbType.Bool);

        // -----------------------------------------------------
        // MANAGEMENT APPROVAL STATUS
        // -----------------------------------------------------

        schema.Add("ManagementApprovalLacking", BigQueryDbType.Bool);
        schema.Add("ManagementApprovalValid", BigQueryDbType.Bool);
        schema.Add("ManagementApprovalWasInvalidated", BigQueryDbType.Bool);
        schema.Add("ManagementApprovalsEnabled", BigQueryDbType.Bool);

        // -----------------------------------------------------
        // ADDITIONAL APPROVAL INFORMATION
        // -----------------------------------------------------

        schema.Add("IssuableApprovalKind", BigQueryDbType.String);
        schema.Add("ApprovalHash", BigQueryDbType.String);

        // -----------------------------------------------------
        // CALCULATED PAY PERIOD TOTALS
        // -----------------------------------------------------

        schema.Add("TotalSeconds", BigQueryDbType.Int64);
        schema.Add("NonOTSeconds", BigQueryDbType.Int64);
        schema.Add("OT1Seconds", BigQueryDbType.Int64);
        schema.Add("OT2Seconds", BigQueryDbType.Int64);
        schema.Add("BreakSeconds", BigQueryDbType.Int64);
        schema.Add("UnpaidSeconds", BigQueryDbType.Int64);

        // -----------------------------------------------------
        // COLLECTION COUNTS
        // -----------------------------------------------------

        schema.Add("DayCount", BigQueryDbType.Int64);
        schema.Add("LineCount", BigQueryDbType.Int64);
        schema.Add("NotificationCount", BigQueryDbType.Int64);

        // -----------------------------------------------------
        // UNRECOGNIZED API PROPERTIES
        // -----------------------------------------------------

        schema.Add(
            nameof(Timecard.AdditionalData),
            BigQueryDbType.Json);

        return schema.Build();
    }


    // =========================================================
    // TIMECARD PUNCH STATUS
    // =========================================================

    public static TableSchema TimecardPunchStatus()
    {
        var schema = CreateBaseSchema();

        schema.Add(
            nameof(ApiResponseTimecardPunchStatus.Site),
            BigQueryDbType.Int64);

        schema.Add("PayPeriodBeginDate", BigQueryDbType.Date);
        schema.Add("PayPeriodEndDate", BigQueryDbType.Date);
        schema.Add("LastFinalizationDate", BigQueryDbType.Date);

        schema.Add(
            nameof(ApiResponseTimecardPunchStatus.Employees),
            BigQueryDbType.Json);

        return schema.Build();
    }


    // =========================================================
    // TIMECARD SUMMARY
    // =========================================================

    public static TableSchema TimecardSummary()
    {
        var schema = CreateBaseSchema();

        // Employee identifiers
        schema.Add("EmployeeUniqueId", BigQueryDbType.Int64);
        schema.Add("EmployeeCode", BigQueryDbType.String);

        // Pay period
        schema.Add("PayPeriodBeginDate", BigQueryDbType.Date);
        schema.Add("PayPeriodEndDate", BigQueryDbType.Date);
        schema.Add("IsFinalized", BigQueryDbType.Bool);

        // Summary counts
        schema.Add(
            nameof(TimecardSummaryRecord.MissCount),
            BigQueryDbType.Int64);

        schema.Add(
            nameof(TimecardSummaryRecord.EditCount),
            BigQueryDbType.Int64);

        schema.Add(
            nameof(TimecardSummaryRecord.AlertCount),
            BigQueryDbType.Int64);

        schema.Add(
            nameof(TimecardSummaryRecord.LineCount),
            BigQueryDbType.Int64);

        schema.Add(
            nameof(TimecardSummaryRecord.IsClockedInNow),
            BigQueryDbType.Bool);

        // Nested information
        schema.Add(
            nameof(TimecardSummaryRecord.Employee),
            BigQueryDbType.Json);

        schema.Add(
            nameof(TimecardSummaryRecord.Approvals),
            BigQueryDbType.Json);

        schema.Add(
            nameof(TimecardSummaryRecord.Summary),
            BigQueryDbType.Json);

        return schema.Build();
    }


    // =========================================================
    // TIMEOFF REQUESTS
    // =========================================================

    public static TableSchema TimeoffRequests()
    {
        var schema = CreateBaseSchema();

        schema.Add(
            nameof(TimeoffRequest.AdditionalData),
            BigQueryDbType.Json);

        return schema.Build();
    }


    // =========================================================
    // TIMEOFF REQUEST CATEGORIES
    // =========================================================

    public static TableSchema TimeoffRequestCategories()
    {
        var schema = CreateBaseSchema();

        schema.Add(
            "Category",
            BigQueryDbType.String,
            BigQueryFieldMode.Required);

        return schema.Build();
    }


    // =========================================================
    // API RESPONSE METADATA
    // =========================================================

    public static TableSchema ApiResponseMetadata()
    {
        var schema = CreateBaseSchema();

        schema.Add(
            "Endpoint",
            BigQueryDbType.String,
            BigQueryFieldMode.Required);

        schema.Add("RecordCount", BigQueryDbType.Int64);
        schema.Add("Metadata", BigQueryDbType.Json);

        return schema.Build();
    }


    // =========================================================
    // INGESTION RUNS
    // =========================================================


    public static TableSchema IngestionRuns()
    {
        return new TableSchemaBuilder
        {
            {
                "RunId",
                BigQueryDbType.String,
                BigQueryFieldMode.Required
            },
            {
                "SiteId",
                BigQueryDbType.String,
                BigQueryFieldMode.Required
            },
            {
                "SnapshotAtUtc",
                BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required
            },
            {
                "StartedAtUtc",
                BigQueryDbType.Timestamp,
                BigQueryFieldMode.Required
            },
            {
                "CompletedAtUtc",
                BigQueryDbType.Timestamp
            },
            {
                "Status",
                BigQueryDbType.String,
                BigQueryFieldMode.Required
            },
            {
                "FailedEndpoint",
                BigQueryDbType.String
            },
            {
                "ErrorMessage",
                BigQueryDbType.String
            },
            {
                "RecordsUploaded",
                BigQueryDbType.Int64
            },
            {
                "DurationSeconds",
                BigQueryDbType.Float64
            },

            // =====================================================
            // MIGRATION RECOVERY AND ATTEMPT TRACKING
            // =====================================================

            {
                "SiteAttemptNumber",
                BigQueryDbType.Int64
            },
            {
                "CapturedAtUtc",
                BigQueryDbType.Timestamp
            },
            {
                "UpdatedAtUtc",
                BigQueryDbType.Timestamp
            },
            {
                "RecoveryRequired",
                BigQueryDbType.Bool
            },
            {
                "RecoveryReason",
                BigQueryDbType.String
            },
            {
                "TablesCompleted",
                BigQueryDbType.Int64
            },
            {
                "TablesExpected",
                BigQueryDbType.Int64
            }
        }.Build();
    }
}