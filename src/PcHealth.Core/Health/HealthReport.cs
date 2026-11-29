using System.Net;
using System.Text;
using PcHealth.Core.Insights;

namespace PcHealth.Core.Health;

/// <summary>
/// Builds a one-page HTML health report that opens in any browser, so it can
/// be saved, printed or emailed (handy when checking someone else's PC).
/// </summary>
public static class HealthReport
{
    public static string BuildHtml(
        string computerName,
        string windowsVersion,
        DateTime generatedLocal,
        IEnumerable<HealthCheckResult> checks,
        IEnumerable<AppUsage> topApps,
        IEnumerable<string> enabledStartupPrograms,
        string appVersion)
    {
        var checkList = checks.OrderByDescending(c => c.Status).ToList();
        int problems = checkList.Count(c => c.Status == HealthStatus.Problem);
        int warnings = checkList.Count(c => c.Status == HealthStatus.Warning);
        string headline = (problems, warnings) switch
        {
            (0, 0) => "Everything looks healthy.",
            (0, _) => $"{warnings} thing{(warnings == 1 ? "" : "s")} worth a look.",
            _ => $"{problems} problem{(problems == 1 ? "" : "s")} to fix" + (warnings > 0 ? $" and {warnings} to check." : "."),
        };

        var sb = new StringBuilder();
        sb.Append("""
            <!doctype html>
            <html lang="en"><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>PC Health Report</title>
            <style>
              :root { --bg:#09090a; --surface:#111113; --border:#26262c; --text:#f2f2f4; --muted:#9a9aa5;
                      --accent:#e5383b; --good:#22c55e; --warn:#f5a524; }
              * { box-sizing:border-box; }
              body { margin:0; background:var(--bg); color:var(--text); font:14px/1.5 "Segoe UI", system-ui, sans-serif; }
              main { max-width:860px; margin:0 auto; padding:32px 20px; }
              .brand { font-weight:900; letter-spacing:.02em; } .brand span { color:var(--accent); }
              .eyebrow { color:var(--accent); font-size:11px; font-weight:600; letter-spacing:.06em; margin-top:28px; }
              h1 { font-size:30px; margin:4px 0; } .muted { color:var(--muted); }
              .meta { display:grid; grid-template-columns:repeat(auto-fit,minmax(180px,1fr)); border:1px solid var(--border);
                      border-radius:10px; background:var(--surface); margin:20px 0; }
              .meta div { padding:12px 14px; border-right:1px solid var(--border); } .meta div:last-child { border-right:0; }
              .label { color:var(--muted); font-size:11px; font-weight:600; letter-spacing:.06em; }
              .mono { font-family:"Cascadia Mono", Consolas, monospace; }
              .card { background:var(--surface); border:1px solid var(--border); border-radius:10px; margin:12px 0 24px; }
              .row { display:flex; gap:14px; padding:12px 16px; border-bottom:1px solid var(--border); }
              .row:last-child { border-bottom:0; }
              .status { width:64px; flex:none; font:600 11px "Cascadia Mono", Consolas, monospace; padding-top:2px; }
              .good { color:var(--good); } .warn { color:var(--warn); } .bad { color:var(--accent); } .info { color:var(--muted); }
              .grow { flex:1; } .title { font-weight:600; } .summary { float:right; }
              table { width:100%; border-collapse:collapse; } td, th { text-align:left; padding:8px 16px; border-bottom:1px solid var(--border); }
              th { color:var(--muted); font-size:11px; letter-spacing:.06em; } tr:last-child td { border-bottom:0; }
              @media print { body { background:#fff; color:#000; } .card, .meta { background:#fff; } }
            </style></head><body><main>
            <div class="brand">PCHEALTH<span>CLEANER</span></div>
            """);

        sb.Append($"""
            <div class="eyebrow">HEALTH REPORT</div>
            <h1>{E(computerName)}</h1>
            <div class="muted">{E(headline)}</div>
            <div class="meta">
              <div><div class="label">GENERATED</div><div class="mono">{E(generatedLocal.ToString("g"))}</div></div>
              <div><div class="label">WINDOWS</div><div>{E(windowsVersion)}</div></div>
              <div><div class="label">FIX / CHECK</div><div class="mono">{problems} / {warnings}</div></div>
            </div>
            <div class="label">CHECKS</div><div class="card">
            """);

        foreach (var check in checkList)
        {
            var (css, label) = check.Status switch
            {
                HealthStatus.Good => ("good", "GOOD"),
                HealthStatus.Warning => ("warn", "CHECK"),
                HealthStatus.Problem => ("bad", "FIX"),
                _ => ("info", "INFO"),
            };
            sb.Append($"""
                <div class="row"><div class="status {css}">● {label}</div><div class="grow">
                <span class="title">{E(check.Title)}</span><span class="summary mono">{E(check.Summary)}</span>
                {(string.IsNullOrEmpty(check.Advice) ? "" : $"<div class=\"muted\">{E(check.Advice)}</div>")}
                </div></div>
                """);
        }
        sb.Append("</div>");

        var apps = topApps.ToList();
        if (apps.Count > 0)
        {
            sb.Append("<div class=\"label\">TOP APPS BY MEMORY</div><div class=\"card\"><table><tr><th>APP</th><th>MEMORY</th><th>CPU</th></tr>");
            foreach (var app in apps)
            {
                var name = app.Instances > 1 ? $"{app.Name} ({app.Instances})" : app.Name;
                sb.Append($"<tr><td>{E(name)}</td><td class=\"mono\">{E(HealthRules.FormatBytes(app.MemoryBytes))}</td><td class=\"mono\">{app.CpuPercent:0.0}%</td></tr>");
            }
            sb.Append("</table></div>");
        }

        var startup = enabledStartupPrograms.ToList();
        sb.Append($"<div class=\"label\">STARTS WITH WINDOWS ({startup.Count})</div><div class=\"card\">");
        sb.Append(startup.Count == 0
            ? "<div class=\"row muted\">None</div>"
            : string.Concat(startup.Select(s => $"<div class=\"row\">{E(s)}</div>")));
        sb.Append("</div>");

        sb.Append($"<div class=\"muted\" style=\"font-size:11px\">PC Health Cleaner {E(appVersion)}</div></main></body></html>");
        return sb.ToString();
    }

    private static string E(string text) => WebUtility.HtmlEncode(text);
}
