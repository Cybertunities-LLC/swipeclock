
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

using static BigQueryDataConverter;

public static class BigQueryTimecardApprovalMapper
{
    // =========================================================
    // MAP TIMECARD APPROVALS
    // =========================================================

    public static IEnumerable<object> MapTimecardApprovals(
        ApiResponseTimecards response)
    {
        foreach (var timecard in response.TimeCards)
        {
            var approvals = timecard.Approvals;

            if (approvals == null)
                continue;

            var record = new Dictionary<string, object?>
            {
                ["SiteId"] = timecard.SiteId,

                ["SnapshotAtUtc"] =
                    ToTimestamp(timecard.SnapshotAtUtc),

                ["EmployeeUniqueId"] =
                    timecard.Employee?.UniqueID,

                ["EmployeeCode"] =
                    timecard.Employee?.EmployeeCode,

                ["PayPeriodBeginDate"] =
                    ToDate(response.PayPeriodBeginDate),

                ["PayPeriodEndDate"] =
                    ToDate(response.PayPeriodEndDate),

                ["ApprovalHash"] =
                    approvals.Hash,

                ["IssuableApprovalKind"] =
                    approvals.IssuableApprovalKind,

                ["EmployeeApprovalValid"] =
                    approvals.Status?.EmployeeApprovalValid,

                ["SupervisorApprovalValid"] =
                    approvals.Status?.SupervisorApprovalValid,

                ["ManagementApprovalValid"] =
                    approvals.Status?.ManagementApprovalValid,

                ["ApprovalSetBase64"] =
                    approvals.ApprovalSet,

                ["RawApprovals"] =
                    ToJson(approvals),

                // Initialize decoded fields.
                ["ApprovedAtUtc"] = null,
                ["ApprovalKind"] = null,
                ["ApprovedBy"] = null,
                ["BeginDate"] = null,
                ["EndDate"] = null,
                ["ApprovedDates"] = Array.Empty<string>(),
                ["ApprovedDayCount"] = null,
                ["ApprovedDays"] = null,
                ["ApprovalSetXml"] = null,
                ["DecodeSucceeded"] = null,
                ["DecodeError"] = null
            };

            if (!string.IsNullOrWhiteSpace(
                    approvals.ApprovalSet))
            {
                DecodeApprovalSet(
                    approvals.ApprovalSet,
                    record);
            }

            yield return record;
        }
    }


    // =========================================================
    // DECODE BASE64 APPROVAL XML
    // =========================================================

    private static void DecodeApprovalSet(
        string encodedApprovalSet,
        Dictionary<string, object?> record)
    {
        try
        {
            byte[] xmlBytes =
                Convert.FromBase64String(
                    encodedApprovalSet);

            // Reject malformed UTF-8 instead of silently
            // replacing invalid characters.
            var utf8 = new UTF8Encoding(
                encoderShouldEmitUTF8Identifier: false,
                throwOnInvalidBytes: true);

            string xml = utf8.GetString(xmlBytes)
                .TrimStart('\uFEFF');

            // Preserve the decoded XML even if parsing fails.
            record["ApprovalSetXml"] = xml;

            XDocument document = ParseXml(xml);

            XElement root = document.Root
                ?? throw new FormatException(
                    "Approval XML has no root element.");

            if (root.Name.LocalName != "ApprovalSet")
            {
                throw new FormatException(
                    "Unexpected approval XML root element.");
            }

            // Extract approval-set attributes.
            string? approvedAtUtc =
                ToNullableTimestamp(
                    GetAttribute(root, "ApprovedUTC"));

            string? approvalKind =
                GetAttribute(root, "ApprovalKind");

            string? approvedBy =
                GetAttribute(root, "ApprovedBy");

            // Extract approval-set date range.
            string? beginDate =
                ToDate(GetElementValue(
                    root, "BeginDate"));

            string? endDate =
                ToDate(GetElementValue(
                    root, "EndDate"));

            // Extract individual dates and object references.
            var approvedDays =
                ParseApprovedDays(root);

            var approvedDates = approvedDays
                .Select(day => day.Date)
                .OfType<string>()
                .Distinct(StringComparer.Ordinal)
                .ToArray();

            // Populate decoded fields only after successful
            // parsing and conversion.
            record["ApprovedAtUtc"] =
                approvedAtUtc;

            record["ApprovalKind"] =
                approvalKind;

            record["ApprovedBy"] =
                approvedBy;

            record["BeginDate"] =
                beginDate;

            record["EndDate"] =
                endDate;

            record["ApprovedDates"] =
                approvedDates;

            record["ApprovedDayCount"] =
                approvedDays.Count;

            record["ApprovedDays"] =
                ToJson(approvedDays);

            record["DecodeSucceeded"] =
                true;

            record["DecodeError"] =
                null;
        }
        catch (Exception ex) when (
            ex is FormatException ||
            ex is XmlException ||
            ex is DecoderFallbackException ||
            ex is OverflowException ||
            ex is ArgumentException)
        {
            // Preserve the original approval data.
            // Do not fail the entire site for malformed XML.

            record["DecodeSucceeded"] = false;

            record["DecodeError"] =
                $"{ex.GetType().Name}: {ex.Message}";

            Console.WriteLine(
                $"WARNING: Unable to decode approval set " +
                $"for site {record["SiteId"]}, " +
                $"employee {record["EmployeeUniqueId"]}.");
        }
    }


    // =========================================================
    // SECURE XML PARSING
    // =========================================================

    private static XDocument ParseXml(string xml)
    {
        var settings = new XmlReaderSettings
        {
            // Prevent external entity processing.
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,

            // Limit XML document size.
            MaxCharactersInDocument =
                16 * 1024 * 1024,

            MaxCharactersFromEntities = 1024
        };

        using var stringReader =
            new StringReader(xml);

        using var xmlReader =
            XmlReader.Create(
                stringReader,
                settings);

        return XDocument.Load(xmlReader);
    }


    // =========================================================
    // PARSE APPROVED DAYS
    // =========================================================

    private static List<ApprovedDayRecord> ParseApprovedDays(
        XElement root)
    {
        var approvedDays =
            new List<ApprovedDayRecord>();

        XElement? approvedDaysElement =
            GetElement(root, "ApprovedDays");

        if (approvedDaysElement == null)
            return approvedDays;

        foreach (XElement day in GetElements(
                     approvedDaysElement,
                     "ApprovedDay"))
        {
            string? employeeId =
                GetAttribute(day, "EmployeeID");

            string? date =
                ToDate(
                    GetElementValue(day, "Date"));

            var objectSets =
                ParseApprovedObjectSets(day);

            approvedDays.Add(
                new ApprovedDayRecord
                {
                    EmployeeId = employeeId,
                    Date = date,
                    ApprovedObjectSets = objectSets
                });
        }

        return approvedDays;
    }


    // =========================================================
    // PARSE APPROVED OBJECT SETS
    // =========================================================

    private static List<ApprovedObjectSetRecord>
        ParseApprovedObjectSets(XElement approvedDay)
    {
        var objectSets =
            new List<ApprovedObjectSetRecord>();

        XElement? objectSetsElement =
            GetElement(
                approvedDay,
                "ApprovedObjectSets");

        if (objectSetsElement == null)
            return objectSets;

        foreach (XElement objectSet in GetElements(
                     objectSetsElement,
                     "ApprovedObjectSet"))
        {
            string? className =
                GetAttribute(
                    objectSet,
                    "ClassName");

            XElement? instanceIdsElement =
                GetElement(
                    objectSet,
                    "InstanceIDs");

            var instanceIds =
                new List<string>();

            if (instanceIdsElement != null)
            {
                foreach (XElement instanceId
                         in instanceIdsElement.Elements())
                {
                    string value =
                        instanceId.Value.Trim();

                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        instanceIds.Add(value);
                    }
                }
            }

            objectSets.Add(
                new ApprovedObjectSetRecord
                {
                    ClassName = className,
                    InstanceIds = instanceIds
                });
        }

        return objectSets;
    }


    // =========================================================
    // XML HELPER METHODS
    // =========================================================

    private static string? GetAttribute(
        XElement element,
        string attributeName)
    {
        return element.Attributes()
            .FirstOrDefault(attribute =>
                attribute.Name.LocalName ==
                attributeName)
            ?.Value;
    }


    private static XElement? GetElement(
        XElement element,
        string elementName)
    {
        return element.Elements()
            .FirstOrDefault(child =>
                child.Name.LocalName ==
                elementName);
    }


    private static IEnumerable<XElement> GetElements(
        XElement element,
        string elementName)
    {
        return element.Elements()
            .Where(child =>
                child.Name.LocalName ==
                elementName);
    }


    private static string? GetElementValue(
        XElement element,
        string elementName)
    {
        return GetElement(
            element,
            elementName)?.Value;
    }


    // =========================================================
    // INTERNAL APPROVAL RECORD MODELS
    // =========================================================

    private sealed class ApprovedDayRecord
    {
        public string? EmployeeId { get; set; }

        public string? Date { get; set; }

        public List<ApprovedObjectSetRecord>
            ApprovedObjectSets { get; set; } = new();
    }


    private sealed class ApprovedObjectSetRecord
    {
        public string? ClassName { get; set; }

        public List<string> InstanceIds
            { get; set; } = new();
    }
}
