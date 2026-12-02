using System.Text.RegularExpressions;

namespace Bit.BlazorUI.Tests.E2E;

// DIAG: what WebKit reports for a fetch the page being left starts while the navigation away is still provisional
// (the next document's response is held back), next to the same fetch on a page that stays.
[TestClass]
[E2ERetry]
public class ProvisionalFetchDiagTests : E2ETestBase
{
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task AFetchStartedByThePageBeingLeft(bool leaving)
    {
        AllowConsoleErrors = AllowPageErrors = true;

        await OpenAsync("/");

        var log = new List<string>();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Note(string entry) { lock (log) log.Add($"{clock.ElapsedMilliseconds,6} {entry}"); }

        Page.Request += (_, r) => Note($"request{(r.IsNavigationRequest ? " NAV" : "")} {r.ResourceType} {r.Url}");
        Page.RequestFailed += (_, r) => Note($"requestfailed ({r.Failure}) {r.Url}");
        Page.RequestFinished += (_, r) => Note($"requestfinished {r.Url}");
        Page.Console += (_, m) => Note($"console.{m.Type} {m.Text}");
        Page.PageError += (_, e) => Note($"pageerror {e.Split('\n')[0]}");
        Page.FrameNavigated += (_, f) => { if (f.ParentFrame is null) Note($"commit {f.Url}"); };

        // Holds the next document's response back for three seconds, so the navigation away stays provisional.
        await Page.RouteAsync(new Regex(@"diag-provisional"), async route =>
        {
            Note($"route holds {route.Request.Url}");
            await Task.Delay(3000);
            await route.ContinueAsync();
        });

        await Page.EvaluateAsync("""
            () => setTimeout(() => {
                console.log('fetch starts');
                fetch('/samples/pdf-not-a-pdf.pdf?diag').then(r => console.log('fetch resolved ' + r.status), e => console.log('fetch rejected ' + e));
            }, 1000)
            """);

        if (leaving)
        {
            Note("navigating away");
            await Page.GotoAsync($"{BaseUrl}/?diag-provisional=1", new() { WaitUntil = WaitUntilState.Commit });
        }
        else
        {
            await Task.Delay(3000);
        }

        await Task.Delay(1000);

        lock (log)
        {
            foreach (var line in log) TestContext!.WriteLine($"[diag] {line}");
            Assert.Fail($"DIAG leaving={leaving}:{Environment.NewLine}{string.Join(Environment.NewLine, log)}");
        }
    }
}
