using OpenTap;
using System;
using System.Collections.Generic;
using System.Linq;

public abstract class BaseTestStep : TestStep
{
    private string GetMeta(string key)
    {
        var p = PlanRun?.Parameters.FirstOrDefault(x => x.Name == key);
        return p?.Value?.ToString() ?? "";
    }

    private void PublishResult(string param, IConvertible value, IConvertible low, IConvertible high,
                             string unit, Verdict verdict)
    {
        var columns = new List<string>();
        var values = new List<IConvertible>();

        // Metadata — only included if the toggle was on in SetupResultFile
        AddMeta("SerialNumber", columns, values);
        AddMeta("ProductName", columns, values);
        AddMeta("ProductNumber", columns, values);
        AddMeta("FixtureName", columns, values);
        AddMeta("FixtureNumber", columns, values);
        AddMeta("FixtureSerial", columns, values);
        AddMeta("ID", columns, values);

        // Result columns — always present
        columns.AddRange(new[] { "StepName", "Parameter", "Value", "LowerLimit", "UpperLimit", "Units", "Status" });
        values.AddRange(new IConvertible[] { Name, param, value, low, high, unit ?? "", verdict.ToString() });

        Results.Publish("TestResults", columns, values.ToArray());
    }

    // Update helper signature to match
    private void AddMeta(string key, List<string> columns, List<IConvertible> values)
    {
        string v = GetMeta(key);
        if (string.IsNullOrEmpty(v)) return;
        columns.Add(key);
        values.Add(v);
    }

    // Update wrappers to pass IConvertible
    protected void PublishDouble(string param, double value, double low, double high,
                                 string unit, Verdict verdict)
    {
        Log.Info($"[{Name}] {param} = {value} ({unit}) | Limits [{low}, {high}] | {verdict}");
        PublishResult(param, value, low, high, unit, verdict);
    }

    protected void PublishString(string param, string actual, string low, string high,
                                 string unit, Verdict verdict)
    {
        Log.Info($"[{Name}] {param} = '{actual}' | Expected '{low}' | {verdict}");
        PublishResult(param, actual, low, high, unit, verdict);
    }
}