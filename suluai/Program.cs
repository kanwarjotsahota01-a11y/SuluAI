using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SuluAI;

internal static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length == 1 && args[0] == "--self-test")
        {
            try
            {
                var lines = new System.Collections.Concurrent.ConcurrentQueue<string>();
                var result = Engine.RunAsync("fake:demo", "", "dry-run", "", "hi", lines.Enqueue,
                    _ => Task.FromResult(false), CancellationToken.None).GetAwaiter().GetResult();
                return result == 0 && lines.Any(x => x.Contains("ok=true") || x.Contains("dry-run", StringComparison.OrdinalIgnoreCase)) ? 0 : 1;
            }
            catch { return 2; }
        }
        ApplicationConfiguration.Initialize();
        Application.Run(new Dashboard());
        return 0;
    }
}

internal static class Engine
{
    internal static string Root => AppContext.BaseDirectory;
    internal static string Client => Path.Combine(Root, "bin", "freefall-windows.exe");
    internal static string Brain => Path.Combine(Root, "bin", "freefall-brain.exe");
    internal static bool Ready => File.Exists(Client) && File.Exists(Brain) &&
        File.Exists(Path.Combine(Root, "brain", "python", "python.exe"));
    internal static string? KeyName(string provider) => provider.Split(':')[0] switch
    {
        "openai" => "OPENAI_API_KEY",
        "anthropic" => "ANTHROPIC_API_KEY",
        "gemini" => "GEMINI_API_KEY",
        "openrouter" => "OPENROUTER_API_KEY",
        "deepseek" => "DEEPSEEK_API_KEY",
        "ollama" => "OLLAMA_API_KEY",
        "openai-compatible" => "OPENAI_COMPATIBLE_API_KEY",
        _ => null
    };

    private static ProcessStartInfo Info(string exe, string token, string url, bool isClient)
    {
        var info = new ProcessStartInfo(exe)
        {
            WorkingDirectory = Root, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true
        };
        // Do not inherit settings that could weaken the gate, change recipients,
        // or connect this launch to another agent's brain.
        foreach (string name in info.Environment.Keys.ToArray())
            if (name.StartsWith("FREEFALL_", StringComparison.OrdinalIgnoreCase) ||
                name.Equals("SULUAI_GUI_CONSENT", StringComparison.OrdinalIgnoreCase))
                info.Environment.Remove(name);
        info.Environment["FREEFALL_OWNER_TOKEN"] = token;
        info.Environment["FREEFALL_OWNER_BRAIN"] = url;
        if (isClient) info.Environment["SULUAI_GUI_CONSENT"] = "1";
        return info;
    }

    private static void Add(ProcessStartInfo p, params string[] values)
    {
        foreach (var value in values) p.ArgumentList.Add(value);
    }
    private static Process Launch(ProcessStartInfo info) =>
        Process.Start(info) ?? throw new InvalidOperationException("Could not start bundled engine.");
    private static void Stop(Process? p)
    {
        if (p == null) return;
        try { if (!p.HasExited) { p.Kill(true); p.WaitForExit(5000); } } catch (InvalidOperationException) {}
        catch (System.ComponentModel.Win32Exception) {}
        finally { p.Dispose(); }
    }
    private static async Task Read(StreamReader stream, Action<string> log, CancellationToken ct)
    {
        while (await stream.ReadLineAsync(ct).ConfigureAwait(false) is string line)
            log(line);
    }

    internal static async Task<int> RunAsync(string provider, string key, string mode, string target, string request,
        Action<string> log, Func<string, Task<bool>> ask, CancellationToken ct)
    {
        if (!Ready) throw new InvalidOperationException("Bundled Windows engine files are missing. Reinstall or extract the entire ZIP.");
        bool demo = provider == "fake:demo";
        if (!Regex.IsMatch(provider, @"^[a-z0-9-]+:[A-Za-z0-9_.:/-]+$") ||
            (!demo && !new[]{"openai","anthropic","gemini","openrouter","deepseek","ollama","lmstudio","vllm","openai-compatible"}.Contains(provider.Split(':')[0])))
            throw new ArgumentException("Enter a supported provider:model identifier.");
        if (!new[]{"dry-run","guide","background"}.Contains(mode) || (demo && mode == "background"))
            throw new ArgumentException("This Windows preview supports Demo, Dry run, Guide and app-bound Background.");
        if (!demo && (string.IsNullOrWhiteSpace(target) || !Regex.IsMatch(target, @"^[A-Za-z0-9_. -]{1,100}$")))
            throw new ArgumentException("For private capture, enter one running application's executable name (e.g. notepad).");
        if (string.IsNullOrWhiteSpace(request) || request.Length > 4000)
            throw new ArgumentException("Enter a request of 1–4000 characters.");

        // Never share a brain started by another program. The upstream client
        // verifies our private random owner token before sending a frame.
        int port;
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        string url = $"ws://127.0.0.1:{port}/v1/session";
        string data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SuluAI", "data");
        Directory.CreateDirectory(data);
        string config = Path.Combine(data, "session-" + Guid.NewGuid().ToString("N") + ".toml");
        File.WriteAllText(config, "data_dir = " + JsonSerializer.Serialize(data) +
            "\nmax_edge = 1280\nfps = 2.0\nconfirmations = true\nrisk_check = \"mutating\"\ngate_profile = \"main\"\n");

        Process? brain = null, client = null;
        string Redact(string line) => string.IsNullOrEmpty(key) ? line : line.Replace(key, "[redacted]", StringComparison.Ordinal);
        try
        {
            var bp = Info(Brain, token, url, false);
            if (!string.IsNullOrEmpty(key) && KeyName(provider) is string env) bp.Environment[env] = key;
            Add(bp, "--host", "127.0.0.1", "--port", port.ToString(), "--provider", provider,
                "--decider", "local", "--config", config, "--only-named-hosted");
            brain = Launch(bp);
            var brainOut = Read(brain.StandardOutput, l => log("[brain] " + Redact(l)), ct);
            var brainErr = Read(brain.StandardError, l => log("[brain] " + Redact(l)), ct);
            bool listening = false;
            for (int i = 0; i < 240 && !brain.HasExited; i++)
            {
                ct.ThrowIfCancellationRequested();
                try { using var probe = new TcpClient(); await probe.ConnectAsync(IPAddress.Loopback, port, ct).ConfigureAwait(false); listening = true; break; }
                catch (SocketException) { await Task.Delay(250, ct).ConfigureAwait(false); }
            }
            if (!listening) throw new InvalidOperationException("Brain did not start. Review the log and selected model.");

            var cp = Info(Client, token, url, true);
            // The client does not need API secrets.
            foreach (string n in new[]{"OPENAI_API_KEY","ANTHROPIC_API_KEY","CLAUDE_API_KEY","GEMINI_API_KEY","GOOGLE_API_KEY",
                "OPENROUTER_API_KEY","DEEPSEEK_API_KEY","OLLAMA_API_KEY","OPENAI_COMPATIBLE_API_KEY"})
                cp.Environment.Remove(n);
            Add(cp, "--brain", url, "--mode", mode, "--seconds", "120", "--text", request);
            if (demo) Add(cp, "--fake");
            if (!demo) Add(cp, "--private", target);
            client = Launch(cp);
            var output = Read(client.StandardOutput, l => log(Redact(l)), ct);
            var stderr = Task.Run(async () =>
            {
                bool answered = false;
                while (await client.StandardError.ReadLineAsync(ct).ConfigureAwait(false) is string line)
                {
                    if (!answered && line.StartsWith("SULUAI_CONSENT_REQUIRED: ", StringComparison.Ordinal))
                    {
                        answered = true;
                        var ok = await ask(line["SULUAI_CONSENT_REQUIRED: ".Length..]).ConfigureAwait(false);
                        ct.ThrowIfCancellationRequested();
                        await client.StandardInput.WriteLineAsync(ok ? "yes" : "n").ConfigureAwait(false);
                        await client.StandardInput.FlushAsync().ConfigureAwait(false);
                    }
                    else log(Redact(line));
                }
            }, ct);
            await client.WaitForExitAsync(ct).ConfigureAwait(false);
            await Task.WhenAll(output, stderr).ConfigureAwait(false);
            return client.ExitCode;
        }
        finally
        {
            Stop(client); Stop(brain);
            try { File.Delete(config); } catch (IOException) {}
        }
    }
}

internal sealed class Dashboard : Form
{
    private readonly Color panel = Color.FromArgb(24,24,27), text = Color.FromArgb(245,245,245),
        muted = Color.FromArgb(161,161,170), red = Color.FromArgb(255,0,60);
    private readonly ComboBox provider = new(), mode = new();
    private readonly TextBox target = new(), key = new(), prompt = new(), log = new();
    private readonly Button run = new(), stop = new();
    private readonly Label status = new();
    private CancellationTokenSource? active;
    public Dashboard()
    {
        Text = "SULUAI • HXPPY — Windows preview";
        BackColor = Color.FromArgb(8,8,8); ForeColor = text;
        Font = new Font("Segoe UI", 10);
        MinimumSize = new Size(700, 620); Size = new Size(940, 750);
        StartPosition = FormStartPosition.CenterScreen;
        var root = new TableLayoutPanel { Dock=DockStyle.Fill, Padding=new Padding(24), ColumnCount=1, RowCount=8 };
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 84));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 78));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 104));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 47));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 35));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var header = new FlowLayoutPanel { Dock=DockStyle.Fill, FlowDirection=FlowDirection.TopDown, WrapContents=false };
        header.Controls.Add(new Label { Text="SULUAI", Font=new Font("Segoe UI",30,FontStyle.Bold), ForeColor=red, AutoSize=true });
        header.Controls.Add(new Label { Text="Your voice. Your AI. Your computer.  •  Windows preview 1.0.0", ForeColor=muted, AutoSize=true });
        root.Controls.Add(header,0,0);
        provider.Items.AddRange(new object[]{"fake:demo","ollama:your-vision-model","lmstudio:your-vision-model",
            "openai:your-model","anthropic:your-model","gemini:your-model","openrouter:your-model","deepseek:your-model"});
        provider.Text="fake:demo"; provider.DropDownStyle=ComboBoxStyle.DropDown; Style(provider);
        mode.Items.AddRange(new object[]{"dry-run","guide","background"}); mode.SelectedIndex=0; mode.DropDownStyle=ComboBoxStyle.DropDownList; Style(mode);
        root.Controls.Add(Pair("Model provider — enter an installed or API model ID",provider,"Task mode",mode),0,1);
        target.PlaceholderText="notepad, explorer, CalculatorApp"; Style(target);
        key.PlaceholderText="Optional; held only in memory for this task"; key.UseSystemPasswordChar=true; Style(key);
        root.Controls.Add(Pair("Private target app (required for real screen tasks)",target,"API key (optional)",key),0,2);
        root.Controls.Add(new Label{Text="Demo is offline. Real tasks share only the target application after consent.",ForeColor=muted,Dock=DockStyle.Fill},0,3);
        prompt.Multiline=true; prompt.PlaceholderText="What should SuluAI do?"; prompt.ScrollBars=ScrollBars.Vertical; Style(prompt);
        root.Controls.Add(prompt,0,4);
        var buttons = new FlowLayoutPanel{Dock=DockStyle.Fill, FlowDirection=FlowDirection.LeftToRight, WrapContents=false};
        StyleButton(run,"Run task",red); StyleButton(stop,"Stop",panel); stop.Enabled=false;
        buttons.Controls.Add(run); buttons.Controls.Add(stop); root.Controls.Add(buttons,0,5);
        status.Text=Engine.Ready?"Ready • Offline Demo selected":"Engine missing • Extract the complete release package";
        status.ForeColor=muted; status.Dock=DockStyle.Fill; root.Controls.Add(status,0,6);
        log.Multiline=true; log.ReadOnly=true; log.ScrollBars=ScrollBars.Vertical; log.Font=new Font("Consolas", 10);
        Style(log); root.Controls.Add(log,0,7);
        run.Click+=async (_,_)=>await Start();
        stop.Click+=(_,_)=>active?.Cancel();
        FormClosing+=(_,e)=>{ if(active!=null){ e.Cancel=true; active.Cancel(); status.Text="Stopping; close after the task has stopped."; }};
        provider.TextChanged+=(_,_)=>{ if(provider.Text=="fake:demo"){ mode.SelectedIndex=0; }};
        AcceptButton=run;
    }
    private void Style(Control c) { c.BackColor=panel; c.ForeColor=text; c.Dock=DockStyle.Fill; }
    private void StyleButton(Button b,string label,Color bg)
    {
        b.Text=label; b.Width=145; b.Height=38; b.BackColor=bg; b.ForeColor=text; b.FlatStyle=FlatStyle.Flat;
        b.FlatAppearance.BorderSize=0; b.Font=new Font("Segoe UI",10,FontStyle.Bold);
    }
    private Control Pair(string label1,Control a,string label2,Control b)
    {
        var grid=new TableLayoutPanel{Dock=DockStyle.Fill,ColumnCount=2,RowCount=2};
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,65)); grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,35));
        grid.RowStyles.Add(new RowStyle(SizeType.Absolute,26)); grid.RowStyles.Add(new RowStyle(SizeType.Percent,100));
        grid.Controls.Add(new Label{Text=label1,ForeColor=muted,AutoSize=true},0,0);
        grid.Controls.Add(new Label{Text=label2,ForeColor=muted,AutoSize=true},1,0);
        grid.Controls.Add(a,0,1);grid.Controls.Add(b,1,1);return grid;
    }
    private void AddLog(string s)
    {
        if(IsDisposed || !IsHandleCreated)return;
        if(InvokeRequired){ BeginInvoke(new Action(()=>AddLog(s)));return; }
        if(log.TextLength>100000)log.Clear();
        log.AppendText(s.Replace("Freefall","SuluAI engine")+Environment.NewLine);
    }
    private Task<bool> Ask(string message)
    {
        var result=new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        if(IsDisposed || !IsHandleCreated){result.SetResult(false);return result.Task;}
        BeginInvoke(new Action(()=>{
            if(active?.IsCancellationRequested!=false){result.TrySetResult(false);return;}
            var answer=MessageBox.Show(this,message.Replace("Freefall","SuluAI engine")+
                "\n\nThis run uses Private mode for the target app. Allow this specific capture and model?", "SULUAI • Screen sharing consent",
                MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2);
            result.TrySetResult(answer==DialogResult.Yes);
        }));
        return result.Task;
    }
    private async Task Start()
    {
        if(active!=null)return;
        var selected=provider.Text.Trim(); var selectedMode=mode.Text; var selectedTarget=target.Text.Trim();
        var apiKey=key.Text; key.Clear(); var task=prompt.Text.Trim();
        if(selected!="fake:demo" && selectedMode=="background" &&
            MessageBox.Show(this,"Background mode may act inside the named application. Continue? Risky actions remain blocked by the headless safety gate.",
                "Confirm app control",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)!=DialogResult.Yes)return;
        active=new CancellationTokenSource();run.Enabled=false;stop.Enabled=true;
        provider.Enabled=mode.Enabled=target.Enabled=key.Enabled=prompt.Enabled=false;
        status.Text="Starting bundled engine…"; log.Clear();
        try
        {
            int code=await Task.Run(()=>Engine.RunAsync(selected,apiKey,selectedMode,selectedTarget,task,AddLog,Ask,active.Token));
            status.Text=code==0?"Engine finished • review the output":"Engine exited with code "+code+" • review the output";
        }
        catch(OperationCanceledException){status.Text="Stopped";}
        catch(Exception ex){status.Text="Task could not complete";AddLog(ex.Message);}
        finally
        {
            active.Dispose();active=null;run.Enabled=true;stop.Enabled=false;
            provider.Enabled=mode.Enabled=target.Enabled=key.Enabled=prompt.Enabled=true;
        }
    }
}
