using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web;

namespace Birdcage.Core;

public sealed class BlockedPageServer : IDisposable
{
    private readonly Func<StateSnapshot> _snapshotProvider;
    private readonly Action<Guid> _onToggleGoal;
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private Task? _acceptLoop;

    public int Port { get; private set; }
    public Uri BlockedUri => new($"http://127.0.0.1:{Port}/blocked");

    public BlockedPageServer(Func<StateSnapshot> snapshotProvider, Action<Guid> onToggleGoal)
    {
        _snapshotProvider = snapshotProvider ?? throw new ArgumentNullException(nameof(snapshotProvider));
        _onToggleGoal = onToggleGoal ?? throw new ArgumentNullException(nameof(onToggleGoal));
    }

    public void Start(int preferredPort = 48912)
    {
        Stop();

        TcpListener listener;
        try
        {
            listener = new TcpListener(IPAddress.Loopback, preferredPort);
            listener.Start();
        }
        catch
        {
            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
        }

        _listener = listener;
        Port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _cts = new CancellationTokenSource();
        var token = _cts.Token;
        _acceptLoop = Task.Run(() => AcceptLoopAsync(listener, token), token);
    }

    public void Stop()
    {
        try
        {
            _cts?.Cancel();
        }
        catch
        {
        }

        try
        {
            _listener?.Stop();
        }
        catch
        {
        }

        _listener = null;
        _cts?.Dispose();
        _cts = null;
    }

    public void Dispose() => Stop();

    private async Task AcceptLoopAsync(TcpListener listener, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                var client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false);
                _ = Task.Run(() => HandleClientAsync(client, ct), ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (ObjectDisposedException)
            {
                break;
            }
            catch
            {
                if (ct.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private async Task HandleClientAsync(TcpClient client, CancellationToken ct)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 3000;
                client.SendTimeout = 3000;
                await using var stream = client.GetStream();

                var buffer = new byte[16384];
                var read = await stream.ReadAsync(buffer.AsMemory(0, buffer.Length), ct).ConfigureAwait(false);
                if (read <= 0)
                {
                    return;
                }

                var rawRequest = Encoding.UTF8.GetString(buffer, 0, read);
                var response = Route(rawRequest);
                var responseBytes = Encoding.UTF8.GetBytes(response);
                await stream.WriteAsync(responseBytes, ct).ConfigureAwait(false);
                await stream.FlushAsync(ct).ConfigureAwait(false);
            }
            catch
            {
                // Ignore client disconnects.
            }
        }
    }

    private string Route(string request)
    {
        var lineEnd = request.IndexOf("\r\n", StringComparison.Ordinal);
        var firstLine = lineEnd >= 0 ? request[..lineEnd] : request;
        var parts = firstLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var method = parts.Length > 0 ? parts[0] : "GET";
        var target = parts.Length > 1 ? parts[1] : "/blocked";

        if (string.Equals(method, "POST", StringComparison.OrdinalIgnoreCase)
            && target.StartsWith("/toggle-goal", StringComparison.Ordinal))
        {
            if (Uri.TryCreate("http://127.0.0.1" + target, UriKind.Absolute, out var uri))
            {
                var query = HttpUtility.ParseQueryString(uri.Query);
                var idStr = query["id"];
                if (Guid.TryParse(idStr, out var goalId))
                {
                    _onToggleGoal(goalId);
                }
            }

            return BuildHttpResponse("200 OK", "application/json", "{\"ok\":true}");
        }

        var snapshot = _snapshotProvider();
        var html = RenderHtml(snapshot);
        return BuildHttpResponse("200 OK", "text/html; charset=utf-8", html);
    }

    private static string BuildHttpResponse(string status, string contentType, string body)
    {
        var byteLength = Encoding.UTF8.GetByteCount(body);
        return $"HTTP/1.1 {status}\r\n" +
               $"Content-Type: {contentType}\r\n" +
               $"Content-Length: {byteLength}\r\n" +
               "Cache-Control: no-store\r\n" +
               "Connection: close\r\n" +
               "\r\n" +
               body;
    }

    public static string HtmlEscape(string text)
    {
        return text
            .Replace("&", "&amp;", StringComparison.Ordinal)
            .Replace("<", "&lt;", StringComparison.Ordinal)
            .Replace(">", "&gt;", StringComparison.Ordinal)
            .Replace("\"", "&quot;", StringComparison.Ordinal)
            .Replace("'", "&#39;", StringComparison.Ordinal);
    }

    public static string RenderHtml(StateSnapshot snapshot)
    {
        var headline = HtmlEscape(Roasts.RandomFrom(Roasts.BlockedPageHeadlines));
        var subtitle = HtmlEscape(Roasts.RandomFrom(Roasts.BlockedPageSubtitles));
        var focusTime = HtmlEscape(DurationFormatter.Short(snapshot.CurrentFocusSeconds()));
        var peeks = snapshot.Stats.PeeksBlocked;
        var resisted = snapshot.Stats.UnblockAttemptsAbandoned;

        string goalsMarkup;
        if (snapshot.Goals.Count == 0)
        {
            goalsMarkup = """
                <div class="empty-goals">
                  No goals added yet. Click the Birdcage icon in your system tray and write down what actually matters today.
                </div>
                """;
        }
        else
        {
            var sb = new StringBuilder();
            sb.AppendLine("<div class=\"goal-list\">");
            foreach (var goal in snapshot.Goals)
            {
                var checkedAttr = goal.Done ? "checked" : string.Empty;
                var doneClass = goal.Done ? "done" : string.Empty;
                var escapedText = HtmlEscape(goal.Text);
                sb.AppendLine(
                    $"  <label class=\"goal {doneClass}\">" +
                    $"<input type=\"checkbox\" {checkedAttr} onchange=\"toggleGoal('{goal.Id:D}', this)\" />" +
                    $"<span>{escapedText}</span></label>");
            }

            sb.AppendLine("</div>");
            goalsMarkup = sb.ToString();
        }

        return $$"""
            <!doctype html>
            <html lang="en">
            <head>
              <meta charset="utf-8" />
              <meta name="viewport" content="width=device-width, initial-scale=1" />
              <title>Birdcage — X is blocked</title>
              <style>
                :root {
                  color-scheme: dark;
                  --bg: #0b0b0d;
                  --card: #141418;
                  --border: #26262e;
                  --text: #f4f4f6;
                  --muted: #9a9aa6;
                  --accent: #ef4444;
                  --green: #22c55e;
                }
                * { box-sizing: border-box; }
                body {
                  margin: 0;
                  min-height: 100vh;
                  background: radial-gradient(circle at top, #1b1114 0%, var(--bg) 52%);
                  color: var(--text);
                  font-family: "Segoe UI Variable", "Segoe UI", "Inter", system-ui, sans-serif;
                  display: flex;
                  align-items: center;
                  justify-content: center;
                  padding: 32px;
                }
                .wrap {
                  width: 100%;
                  max-width: 660px;
                }
                .badge {
                  display: inline-flex;
                  align-items: center;
                  gap: 8px;
                  font-size: 12px;
                  font-weight: 700;
                  letter-spacing: 0.1em;
                  text-transform: uppercase;
                  color: #fca5a5;
                  background: rgba(239, 68, 68, 0.14);
                  border: 1px solid rgba(239, 68, 68, 0.35);
                  padding: 6px 12px;
                  border-radius: 999px;
                  margin-bottom: 18px;
                }
                h1 {
                  margin: 0 0 12px;
                  font-size: clamp(28px, 5vw, 42px);
                  line-height: 1.08;
                  letter-spacing: -0.03em;
                }
                .subtitle {
                  margin: 0 0 28px;
                  font-size: 17px;
                  line-height: 1.5;
                  color: var(--muted);
                }
                .card {
                  background: var(--card);
                  border: 1px solid var(--border);
                  border-radius: 16px;
                  padding: 22px 24px;
                  margin-bottom: 18px;
                }
                .card-title {
                  font-size: 12px;
                  font-weight: 700;
                  letter-spacing: 0.08em;
                  text-transform: uppercase;
                  color: var(--muted);
                  margin: 0 0 14px;
                }
                .goal-list {
                  display: flex;
                  flex-direction: column;
                  gap: 10px;
                }
                .goal {
                  display: flex;
                  align-items: flex-start;
                  gap: 12px;
                  padding: 10px 12px;
                  border-radius: 10px;
                  background: rgba(255,255,255,0.03);
                  border: 1px solid rgba(255,255,255,0.05);
                  cursor: pointer;
                  font-size: 16px;
                  line-height: 1.4;
                  transition: background 0.15s ease;
                }
                .goal:hover { background: rgba(255,255,255,0.06); }
                .goal input {
                  margin-top: 3px;
                  width: 18px;
                  height: 18px;
                  accent-color: var(--green);
                  cursor: pointer;
                }
                .goal.done span {
                  text-decoration: line-through;
                  color: var(--muted);
                }
                .empty-goals {
                  color: var(--muted);
                  font-size: 15px;
                  line-height: 1.5;
                }
                .stats {
                  display: grid;
                  grid-template-columns: repeat(3, 1fr);
                  gap: 12px;
                }
                .stat {
                  background: var(--card);
                  border: 1px solid var(--border);
                  border-radius: 14px;
                  padding: 16px;
                  text-align: center;
                }
                .stat-value {
                  font-size: 24px;
                  font-weight: 700;
                  letter-spacing: -0.02em;
                  margin-bottom: 4px;
                }
                .stat-label {
                  font-size: 12px;
                  color: var(--muted);
                }
                .footer {
                  margin-top: 22px;
                  font-size: 13px;
                  color: #6b6b76;
                  text-align: center;
                }
              </style>
            </head>
            <body>
              <main class="wrap">
                <div class="badge">Birdcage Active</div>
                <h1>{{headline}}</h1>
                <p class="subtitle">{{subtitle}}</p>

                <section class="card">
                  <div class="card-title">Your Actual Goals For Today</div>
                  {{goalsMarkup}}
                </section>

                <section class="stats">
                  <div class="stat">
                    <div class="stat-value">{{focusTime}}</div>
                    <div class="stat-label">Focused today</div>
                  </div>
                  <div class="stat">
                    <div class="stat-value">{{peeks}}</div>
                    <div class="stat-label">Peeks caught</div>
                  </div>
                  <div class="stat">
                    <div class="stat-value">{{resisted}}</div>
                    <div class="stat-label">Urges defeated</div>
                  </div>
                </section>

                <p class="footer">Close this tab (Ctrl+W) and get back to what you were doing. Really want X? Face the Walk of Shame in the system tray.</p>
              </main>
              <script>
                async function toggleGoal(id, el) {
                  el.closest('.goal').classList.toggle('done', el.checked);
                  try {
                    await fetch('/toggle-goal?id=' + encodeURIComponent(id), { method: 'POST' });
                  } catch (_) {}
                }
              </script>
            </body>
            </html>
            """;
    }
}
