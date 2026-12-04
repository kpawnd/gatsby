using System.Diagnostics;
using System.Net.Sockets;
using System.Text.Json;

namespace Gatsby.Tools;

internal sealed class GatsbyForm : Form
{
    private sealed record Choice(string Label, string Value)
    {
        public override string ToString() => Label;
    }

    private readonly ComboBox boss = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 245, AccessibleName = "Boss"
    };
    private readonly ComboBox difficulty = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 110, AccessibleName = "Difficulty"
    };
    private readonly NumericUpDown attempts = new()
    {
        Minimum = 1, Maximum = 100, Value = 3, Width = 68, AccessibleName = "Attempts"
    };
    private readonly NumericUpDown steps = new()
    {
        Minimum = 1, Maximum = 6, Value = 4, Width = 60, AccessibleName = "Steps"
    };
    private readonly CheckBox render = new() { Text = "Render game", Checked = true, AutoSize = true };
    private readonly CheckBox untilWin = new() { Text = "Stop after first win", Checked = true, AutoSize = true };
    private readonly Button start = new() { Text = "Start run", AutoSize = true };
    private readonly Button stop = new() { Text = "Stop run", AutoSize = true, Enabled = false };
    private readonly Button check = new() { Text = "Check game", AutoSize = true };
    private readonly Button logs = new() { Text = "Open logs", AutoSize = true, Enabled = false };
    private readonly Label status = new() { AutoSize = true, Text = "Start Cuphead with Gatsby and load a save." };
    private readonly RichTextBox output = new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, WordWrap = false, AccessibleName = "Run output"
    };
    private CancellationTokenSource? operation;
    private GatsbyConnection? connection;
    private string? logDirectory;
    private bool closing;

    public GatsbyForm()
    {
        Text = "Gatsby – Cuphead";
        ClientSize = new Size(865, 490);
        MinimumSize = new Size(680, 410);
        StartPosition = FormStartPosition.CenterScreen;
        output.Font = new Font(FontFamily.GenericMonospace, 10f);

        boss.Items.AddRange(Bosses);
        boss.SelectedIndex = 0;
        difficulty.Items.AddRange([new Choice("Normal", "Normal"), new Choice("Simple", "Easy"), new Choice("Expert", "Hard")]);
        difficulty.SelectedIndex = 0;

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(12) };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        var options = Row();
        AddField(options, "Boss", boss);
        AddField(options, "Difficulty", difficulty);
        AddField(options, "Attempts", attempts);
        AddField(options, "Steps", steps);
        layout.Controls.Add(options);

        var flags = Row();
        flags.Controls.AddRange([render, untilWin]);
        layout.Controls.Add(flags);
        var actions = Row();
        actions.Controls.AddRange([start, stop, check, logs]);
        layout.Controls.Add(actions);
        status.Margin = new Padding(3, 6, 3, 8);
        layout.Controls.Add(status);
        layout.Controls.Add(output);

        start.Click += async (_, _) =>
        {
            var level = (Choice)boss.SelectedItem!;
            var mode = (Choice)difficulty.SelectedItem!;
            string command = FormattableString.Invariant(
                $"run level={level.Value} difficulty={mode.Value} fights={attempts.Value} steps={steps.Value} every={steps.Value} render={(render.Checked ? 1 : 0)} untilwin={(untilWin.Checked ? 1 : 0)} seed=0 practice=0 hp=1 phase=0");
            await ExecuteAsync(command, run: true);
        };
        check.Click += async (_, _) => await ExecuteAsync("status", run: false);
        stop.Click += async (_, _) => await StopAsync();
        logs.Click += (_, _) => OpenLogs();
        FormClosing += CloseWhenStopped;
    }

    private static FlowLayoutPanel Row() => new() { AutoSize = true, Dock = DockStyle.Fill };

    private static void AddField(Control row, string title, Control field)
    {
        var group = new FlowLayoutPanel
        {
            AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Margin = new Padding(0, 0, 8, 0)
        };
        group.Controls.Add(new Label { Text = title, AutoSize = true });
        group.Controls.Add(field);
        row.Controls.Add(group);
    }

    private async Task ExecuteAsync(string command, bool run)
    {
        if (operation != null) return;
        using var cancel = new CancellationTokenSource();
        if (!run) cancel.CancelAfter(TimeSpan.FromSeconds(5));
        operation = cancel;
        start.Enabled = check.Enabled = false;
        if (run) output.Clear();
        status.Text = "Connecting to Gatsby…";
        try
        {
            using var client = await GatsbyConnection.OpenAsync(cancel.Token);
            connection = client;
            await client.SendAsync(command, cancel.Token);
            stop.Enabled = run;
            while (await client.ReadLineAsync(cancel.Token) is string line)
            {
                if (line == ".") return;
                ShowReply(line);
            }
            status.Text = "Disconnected before Gatsby finished replying.";
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
            status.Text = closing ? "Connection closed." : "Gatsby did not reply in time.";
        }
        catch (SocketException)
        {
            status.Text = "Can't connect to Gatsby. Start Cuphead with the mod installed.";
        }
        catch (Exception error) when (error is IOException or TimeoutException)
        {
            status.Text = error.Message;
        }
        finally
        {
            connection = null;
            operation = null;
            stop.Enabled = false;
            start.Enabled = check.Enabled = true;
            if (closing) Close();
        }
    }

    private async Task StopAsync()
    {
        if (!stop.Enabled || connection == null || operation == null) return;
        var currentOperation = operation;
        stop.Enabled = false;
        status.Text = "Stopping…";
        try
        {
            await connection.SendAsync("stop", currentOperation.Token);
        }
        catch (Exception error) when (error is IOException or SocketException or ObjectDisposedException or OperationCanceledException)
        {
            if (operation != currentOperation) return;
            status.Text = "Couldn't send Stop. Press F10 in Cuphead.";
            stop.Enabled = !closing;
        }
    }

    private async void CloseWhenStopped(object? sender, FormClosingEventArgs e)
    {
        if (operation == null) return;
        e.Cancel = true;
        if (closing) return;
        closing = true;
        operation.CancelAfter(TimeSpan.FromSeconds(3));
        if (stop.Enabled) await StopAsync();
    }

    private void ShowReply(string line)
    {
        try
        {
            using var document = JsonDocument.Parse(line);
            var reply = document.RootElement;
            if (reply.ValueKind != JsonValueKind.Object)
            {
                output.AppendText(line + Environment.NewLine);
                return;
            }

            if (reply.TryGetProperty("log", out var log) && log.ValueKind == JsonValueKind.String)
            {
                logDirectory = log.GetString();
                logs.Enabled = !string.IsNullOrEmpty(logDirectory);
            }
            if (reply.TryGetProperty("error", out var error))
                status.Text = error.ToString();
            else if (reply.TryGetProperty("summary", out var summary) &&
                     reply.TryGetProperty("wins", out var wins) && reply.TryGetProperty("fights", out var fights))
                status.Text = $"Run {summary}: {wins} win(s) in {fights} completed fight(s).";
            else if (reply.TryGetProperty("run", out var level))
                status.Text = $"Running {level}…";
            else if (reply.TryGetProperty("in_game", out var inGame) && reply.TryGetProperty("status", out var gameStatus))
                status.Text = inGame.ValueKind == JsonValueKind.True
                    ? $"Cuphead connected · {gameStatus}"
                    : "Cuphead connected. Load a save to start a run.";
            else if (reply.TryGetProperty("stopped", out _))
                status.Text = "Stopped.";
        }
        catch (JsonException)
        {
            // Preserve diagnostics that are not JSON.
        }
        output.AppendText(line + Environment.NewLine);
    }

    private void OpenLogs()
    {
        if (!Directory.Exists(logDirectory))
        {
            status.Text = "The run log directory is no longer available.";
            return;
        }
        try
        {
            Process.Start(new ProcessStartInfo(logDirectory!) { UseShellExecute = true });
        }
        catch (System.ComponentModel.Win32Exception error)
        {
            status.Text = error.Message;
        }
    }

    private static readonly Choice[] Bosses =
    [
        new("The Root Pack", "Veggies"),
        new("Goopy Le Grande", "Slime"),
        new("Ribby and Croaks", "Frogs"),
        new("Cagney Carnation", "Flower"),
        new("Hilda Berg", "FlyingBlimp"),
        new("Baroness Von Bon Bon", "Baroness"),
        new("Beppi the Clown", "Clown"),
        new("Djimmi the Great", "FlyingGenie"),
        new("Wally Warbles", "FlyingBird"),
        new("Grim Matchstick", "Dragon"),
        new("Rumor Honeybottoms", "Bee"),
        new("Captain Brineybeard", "Pirate"),
        new("Sally Stageplay", "SallyStagePlay"),
        new("Werner Werman", "Mouse"),
        new("Dr. Kahl's Robot", "Robot"),
        new("Cala Maria", "FlyingMermaid"),
        new("Phantom Express", "Train"),
        new("King Dice", "DicePalaceMain"),
        new("The Devil", "Devil"),
        new("Tipsy Troop", "DicePalaceBooze"),
        new("Chips Bettigan", "DicePalaceChips"),
        new("Mr. Wheezy", "DicePalaceCigar"),
        new("Pip and Dot", "DicePalaceDomino"),
        new("Hopus Pocus", "DicePalaceRabbit"),
        new("Phear Lap", "DicePalaceFlyingHorse"),
        new("Pirouletta", "DicePalaceRoulette"),
        new("Mangosteen", "DicePalaceEightBall"),
        new("Mr. Chimes", "DicePalaceFlyingMemory"),
        new("Glumstone the Giant", "OldMan"),
        new("Mortimer Freeze", "SnowCult"),
        new("Moonshine Mob", "RumRunners"),
        new("The Howling Aces", "Airplane"),
        new("Esther Winchester", "FlyingCowboy"),
        new("Chef Saltbaker", "Saltbaker"),
        new("King's Leap: Pawns", "ChessPawn"),
        new("King's Leap: Knight", "ChessKnight"),
        new("King's Leap: Bishop", "ChessBishop"),
        new("King's Leap: Rook", "ChessRook"),
        new("King's Leap: Queen", "ChessQueen"),
        new("Graveyard secret boss", "Graveyard")
    ];
}
