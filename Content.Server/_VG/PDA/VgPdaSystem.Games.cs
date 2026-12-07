// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Content.Shared._VG.NanoUI;
using Content.Shared.GameTicking;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;

namespace Content.Server._VG.PDA;

// vg13 PDA/apps/games/: Minesweeper and Snake II, drawn as pictures at fixed places (the NanoUI canvas tag).
public sealed partial class VgPdaSystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public const string Minesweeper = "minesweeper";
    public const string Snake = "snake";

    /// <summary>vg13 PDA_APP_SNAKEII_MAXSPEED and MAXLABYRINTH.</summary>
    private const int SnakeSpeeds = 9;
    private const int SnakeLabyrinths = 8;

    private static readonly SoundSpecifier SnakeEat = new SoundPathSpecifier("/Audio/_VG/Misc/pda_snake_eat.ogg");
    private static readonly SoundSpecifier SnakeOver = new SoundPathSpecifier("/Audio/_VG/Misc/pda_snake_over.ogg");

    // vg13 minesweeper_station_highscores and minesweeper_best_players; snake_station_highscores and snake_best_players.
    private readonly Dictionary<string, (int Seconds, string Player)> _mineScores = new();
    private readonly (int Score, string Player)[,] _snakeScores = new (int, string)[SnakeSpeeds + 1, SnakeLabyrinths];

    /// <summary>PDAs with a game that runs on the clock.</summary>
    private readonly HashSet<EntityUid> _playing = new();

    private void InitializeGames()
    {
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => ResetScores());
        ResetScores();
    }

    private void ResetScores()
    {
        _mineScores.Clear();
        foreach (var difficulty in new[] { "beginner", "intermediate", "expert" })
        {
            _mineScores[difficulty] = (999, "none");
        }
        for (var speed = 0; speed <= SnakeSpeeds; speed++)
        {
            for (var maze = 0; maze < SnakeLabyrinths; maze++)
            {
                _snakeScores[speed, maze] = (0, "none");
            }
        }
        _playing.Clear();
        ResetPets();
    }

    private static Dictionary<string, object?> Image(string src, int x, int y, string? act = null, string? arg = null)
    {
        return new() { ["src"] = src, ["x"] = x, ["y"] = y, ["act"] = act, ["arg"] = arg };
    }

    /// <summary>A number as pictures of its digits, most significant first.</summary>
    private static void Digits(List<object?> images, string prefix, int value, int digits, int x, int y, int step)
    {
        for (var i = 0; i < digits; i++)
        {
            var digit = value / (int) Math.Pow(10, digits - 1 - i) % 10;
            images.Add(Image(prefix + digit, x + i * step, y));
        }
    }

    private void GameUpdate(float frameTime)
    {
        PetUpdate();
        if (_playing.Count == 0)
            return;
        foreach (var uid in _playing.ToArray())
        {
            if (!TryComp<VgPdaComponent>(uid, out var comp) || !TickGames((uid, comp)))
                _playing.Remove(uid);
        }
    }

    /// <summary>False once nothing on the PDA needs the clock.</summary>
    private bool TickGames(Entity<VgPdaComponent> ent)
    {
        var comp = ent.Comp;
        var now = _timing.CurTime;
        var busy = false;

        // Minesweeper: the reset smiley stays pressed for half a second; the seconds counter runs.
        if (comp.MineResetAt is { } resetAt)
        {
            busy = true;
            if (now >= resetAt)
            {
                comp.MineResetAt = null;
                comp.Mines.Reset();
                comp.MineIngame = false;
                _nano.Update(ent);
            }
        }
        else if (comp.MineIngame && !comp.Mines.GameOver && comp.CurrentApp == Minesweeper)
        {
            busy = true;
            if (now >= comp.MineNextSecond)
            {
                comp.MineNextSecond = now + TimeSpan.FromSeconds(1);
                _nano.Update(ent);
            }
        }

        if (comp.SnakeIngame && (!comp.SnakePaused || comp.SnakeOverPhase > 0))
        {
            busy = true;
            if (now >= comp.SnakeNextTick)
                SnakeTick(ent);
        }

        // Spess Pets lives by the second from the chosen egg to the pet's death, whatever the PDA shows.
        if (comp.Pet.State is 1 or 2)
        {
            busy = true;
            if (now >= comp.Pet.NextTick)
                PetTick(ent);
        }
        return busy;
    }

    #region Minesweeper

    // The page's pictures sit around a div; these put its top left corner on the canvas.
    private const int MineTop = 33;

    private void MinesweeperData(Entity<VgPdaComponent> ent, Dictionary<string, object?> data)
    {
        var comp = ent.Comp;
        var game = comp.Mines;
        var images = new List<object?>();
        var bottom = MineTop + game.Rows * 16;

        // vg13: top = rows * 16 - y * 16, left = x * 16.
        foreach (var tile in game.Tiles)
        {
            var x = tile.X * 16;
            var y = bottom - tile.Y * 16;
            var arg = $"{tile.X},{tile.Y}";
            if (!comp.MineIngame)
            {
                images.Add(Image("minesweeper_tile_full", x, y, "mineNewGame", arg));
                continue;
            }

            string icon;
            if (tile.Dug)
                icon = tile.Mined ? "minesweeper_tile_mine_splode" : tile.Num > 0 ? $"minesweeper_tile_{tile.Num}" : "minesweeper_tile_empty";
            else if (tile.Mined && game.GameOver)
                icon = tile.Flagged == 1 ? "minesweeper_tile_flag" : "minesweeper_tile_mine_unsplode";
            else if (tile.Flagged == 1)
                icon = game.GameOver ? "minesweeper_tile_mine_wrong" : "minesweeper_tile_flag";
            else
                icon = tile.Flagged == 2 ? "minesweeper_tile_question" : "minesweeper_tile_full";
            if (tile.Selected && !game.GameOver)
                icon += "_selected";
            images.Add(Image(icon, x, y, "mineDig", arg));
        }

        if (comp.MineIngame)
        {
            images.Add(Image("minesweeper_flag", 16, bottom + 48, "mineFlag"));
            images.Add(Image("minesweeper_question", 48, bottom + 48, "mineQuestion"));
        }
        images.Add(Image("minesweeper_settings", 96, bottom + 48, "mineSettings"));

        images.Add(Image("minesweeper_frame_smiley", game.Columns * 8 + 3, 0));
        images.Add(Image($"minesweeper_smiley_{game.Face}", game.Columns * 8 + 4, 1, "mineReset"));

        images.Add(Image("minesweeper_frame_counter", 21, 0));
        Digits(images, "minesweeper_counter_", Math.Max(0, game.InitialMines - game.Tiles.Count(t => t.Flagged == 1)), 3, 22, 1, 13);

        images.Add(Image("minesweeper_frame_counter", game.Columns * 16 - 30, 0));
        var time = !comp.MineIngame || game.GameOver ? game.EndTimer : game.Seconds(_timing.CurTime);
        Digits(images, "minesweeper_counter_", time, 3, game.Columns * 16 - 29, 1, 13);

        var right = game.Columns * 16 + 16;
        images.Add(Image("minesweeper_border_cornertopleft", 0, MineTop - 16));
        images.Add(Image("minesweeper_border_cornerbotleft", 0, bottom));
        images.Add(Image("minesweeper_border_cornertopright", right, MineTop - 16));
        images.Add(Image("minesweeper_border_cornerbotright", right, bottom));
        for (var x = 1; x <= game.Columns; x++)
        {
            images.Add(Image("minesweeper_border_top", 16 * x, MineTop - 16));
            images.Add(Image("minesweeper_border_bot", 16 * x, bottom));
        }
        for (var y = 0; y < game.Rows; y++)
        {
            images.Add(Image("minesweeper_border_left", 0, MineTop + 16 * y));
            images.Add(Image("minesweeper_border_right", right, MineTop + 16 * y));
        }

        data["images"] = images;
        data["width"] = Math.Max(right + 16, 128);
        data["height"] = bottom + 80;
        data["mineSettings"] = comp.MineSettings;
        data["difficulty"] = game.Difficulty;
        data["columns"] = game.Columns;
        data["rows"] = game.Rows;
        data["mines"] = game.InitialMines;
        var hasScore = _mineScores.TryGetValue(game.Difficulty, out var score);
        data["bestPlayer"] = hasScore ? score.Player : null;
        data["bestTime"] = hasScore ? score.Seconds : null;
    }

    private VgMineTile? MineTileOf(VgMinesweeperGame game, ref VgNanoActionEvent args)
    {
        if (!args.TryGetString("arg", out var arg))
            return null;
        var parts = arg.Split(',');
        return parts.Length == 2 && int.TryParse(parts[0], out var x) && int.TryParse(parts[1], out var y) ? game.At(x, y) : null;
    }

    private void MinesweeperAction(Entity<VgPdaComponent> ent, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        var game = comp.Mines;
        var now = _timing.CurTime;
        switch (args.Action)
        {
            case "mineNewGame" when !comp.MineIngame && MineTileOf(game, ref args) is { } first:
                comp.MineIngame = true;
                game.Start(first, _random, now);
                MineAfterDig(ent);
                break;

            case "mineDig" when comp.MineIngame && !game.GameOver && MineTileOf(game, ref args) is { } tile:
                game.Dig(tile, now);
                MineAfterDig(ent);
                break;

            // vg13: the flag and question buttons mark the selected tile, or clear the mark it has.
            case "mineFlag" or "mineQuestion" when !game.GameOver:
                var mark = args.Action == "mineFlag" ? 1 : 2;
                foreach (var selected in game.Tiles.Where(t => !t.Dug && t.Selected))
                {
                    selected.Flagged = selected.Flagged == mark ? 0 : mark;
                }
                break;

            // vg13 asks in two dialogs; here the settings open under the board.
            case "mineSettings":
                comp.MineSettings = !comp.MineSettings;
                break;

            case "mineDifficulty" when args.TryGetString("difficulty", out var difficulty):
                args.TryGetInt("columns", out var columns);
                args.TryGetInt("rows", out var rows);
                args.TryGetInt("mines", out var mines);
                game.SetDifficulty(difficulty, columns, rows, mines);
                comp.MineIngame = false;
                comp.MineSettings = false;
                comp.MineResetAt = null;
                break;

            // vg13: the smiley is pressed for half a second, then the board is new.
            case "mineReset":
                game.Face = "press";
                comp.MineResetAt = now + TimeSpan.FromSeconds(0.5);
                _playing.Add(ent);
                break;
        }
    }

    /// <summary>vg13 game_tick() and save_score().</summary>
    private void MineAfterDig(Entity<VgPdaComponent> ent)
    {
        var game = ent.Comp.Mines;
        ent.Comp.MineNextSecond = _timing.CurTime + TimeSpan.FromSeconds(1);
        _playing.Add(ent);
        if (!game.GameOver || game.Face != "win" || !_mineScores.TryGetValue(game.Difficulty, out var best) || game.EndTimer >= best.Seconds)
            return;
        _mineScores[game.Difficulty] = (game.EndTimer, ent.Comp.Owner ?? "none");
    }

    #endregion

    #region Snake II

    // The div's top left corner on the canvas: the score sits above it and a little to its left.
    private const int SnakeLeft = 8;
    private const int SnakeTop = 32;

    private void SnakeData(Entity<VgPdaComponent> ent, Dictionary<string, object?> data)
    {
        var comp = ent.Comp;
        var game = comp.Snake;
        var images = new List<object?> { Image("snake_background", SnakeLeft, SnakeTop) };

        void Add(string src, int left, int top, string? act = null)
        {
            images.Add(Image(src, SnakeLeft + left, SnakeTop + top, act));
        }

        if (!comp.SnakeIngame)
        {
            Add("snake_newgame", 100, 50, "snakeNewGame");
            Add("snake_highscore", 50, 90);
            Digits(images, "snake_", comp.SnakeScores[game.Level, comp.SnakeLabyrinth], 4, SnakeLeft + 210, SnakeTop + 90, 16);
            Add("snake_station", 50, 130);
            Digits(images, "snake_", _snakeScores[game.Level, comp.SnakeLabyrinth].Score, 4, SnakeLeft + 178, SnakeTop + 130, 16);
        }
        else
        {
            if (comp.SnakeLabyrinth > 0)
                Add($"snake_maze{comp.SnakeLabyrinth}", 0, 0);

            static string Name(Direction dir) => dir.ToString().ToLowerInvariant();

            // vg13: top = 152 - y * 16, left = x * 16 - 16.
            foreach (var part in game.Parts)
            {
                if (part.Flicking)
                    continue;
                string icon;
                if (part.Life == 1)
                    icon = $"pda_snake_bodytail_{Name(part.Dir)}";
                else if (part.Corner is { } corner)
                {
                    // Named east/west first, north/south second; a turn into north or south has no "2".
                    icon = part.Dir is Direction.East or Direction.West
                        ? $"pda_snake_bodycorner_{Name(part.Dir)}{Name(corner)}2"
                        : $"pda_snake_bodycorner_{Name(corner)}{Name(part.Dir)}";
                }
                else
                    icon = $"pda_snake_body_{Name(part.Dir)}";
                if (part.Life > 1 && part.IsFull)
                    icon += "_full";
                Add(icon, part.X * 16 - 16, 152 - part.Y * 16);
            }

            Add("pda_snake_egg", game.Egg.X * 16 - 16, 152 - game.Egg.Y * 16);
            if (game.Bonus.Life > 0)
            {
                Add($"pda_snake_bonus{game.Bonus.BonusType}", game.Bonus.X * 16 - 8, 152 - game.Bonus.Y * 16);
                Add($"pda_snake_bonus{game.Bonus.BonusType}", 272, -28);
                Digits(images, "snake_", game.Bonus.Life, 2, SnakeLeft + 294, SnakeTop - 30, 16);
            }
            Digits(images, "snake_", game.Score, 4, SnakeLeft - 6, SnakeTop - 30, 16);

            if (!game.Head.Flicking)
                Add($"pda_snake_head_{Name(game.Head.Dir)}{(game.Head.OpenMouth ? "_open" : "")}", game.Head.X * 16 - 16, 152 - game.Head.Y * 16);
            if (comp.SnakePaused && comp.SnakeOverPhase == 0)
                Add("snake_pause", 128, 50, "snakeUnPause");
        }

        data["images"] = images;
        data["snakeIngame"] = comp.SnakeIngame;
        data["volume"] = comp.SnakeVolume;
        data["level"] = game.Level;
        data["labyrinth"] = comp.SnakeLabyrinth;
        data["gyroscope"] = game.Gyroscope;
        data["bestPlayer"] = _snakeScores[game.Level, comp.SnakeLabyrinth].Player;
    }

    private void SnakeAction(Entity<VgPdaComponent> ent, EntityUid user, ref VgNanoActionEvent args)
    {
        var comp = ent.Comp;
        var game = comp.Snake;
        switch (args.Action)
        {
            case "snakeNewGame" when !comp.SnakeIngame:
                comp.SnakeIngame = true;
                comp.SnakePaused = false;
                comp.SnakeOverPhase = 0;
                comp.SnakePlayer = user;
                game.Start();
                comp.SnakeNextTick = _timing.CurTime;
                _playing.Add(ent);
                break;

            case "snakeDir" when args.TryGetString("dir", out var dir) && Enum.TryParse<Direction>(dir, true, out var input):
                game.LastInput = input;
                break;

            // vg13 pause(): the pause picture starts it again.
            case "snakeUnPause" when comp.SnakeIngame && comp.SnakePaused:
                comp.SnakePaused = false;
                comp.SnakePlayer = user;
                comp.SnakeNextTick = _timing.CurTime;
                _playing.Add(ent);
                break;

            case "snakeLabyrinth" when !comp.SnakeIngame && args.TryGetInt("type", out var type):
                comp.SnakeLabyrinth = Math.Clamp(type, 0, SnakeLabyrinths - 1);
                game.SetLabyrinth(comp.SnakeLabyrinth);
                break;

            case "snakeLevel" when !comp.SnakeIngame && args.TryGetInt("level", out var level):
                game.Level = Math.Clamp(level, 1, SnakeSpeeds);
                break;

            case "snakeGyro":
                game.Gyroscope = !game.Gyroscope;
                break;

            case "snakeVolume" when args.TryGetInt("d", out var d):
                comp.SnakeVolume = Math.Clamp(comp.SnakeVolume + d, 0, 6);
                break;
        }
    }

    private AudioParams SnakeAudio(VgPdaComponent comp) =>
        AudioParams.Default.WithVolume(SharedAudioSystem.GainToVolume(comp.SnakeVolume * 5 / 100f));

    /// <summary>vg13 /datum/pda_app/snake/game_tick(), game_update() and game_over().</summary>
    private void SnakeTick(Entity<VgPdaComponent> ent)
    {
        var comp = ent.Comp;
        var game = comp.Snake;
        var now = _timing.CurTime;

        // vg13 game_over(): the snake blinks four times, half a second off and half on, then the score is kept.
        if (comp.SnakeOverPhase > 0)
        {
            var off = comp.SnakeOverPhase % 2 == 1;
            foreach (var part in game.Parts.Append(game.Head))
            {
                part.Flicking = off;
            }
            if (comp.SnakeOverPhase++ > 8)
            {
                comp.SnakeOverPhase = 0;
                comp.SnakeIngame = false;
                SnakeSaveScore(ent);
            }
            comp.SnakeNextTick = now + TimeSpan.FromSeconds(0.5);
            _nano.Update(ent);
            return;
        }

        // vg13 game_update(): the game only runs while its player has it on screen.
        if (comp.SnakePlayer is not { } player || comp.CurrentApp != Snake || Holder(ent) != player
            || !_ui.IsUiOpen(ent.Owner, VgNanoUiKey.Key, player))
        {
            comp.SnakePaused = true;
            _nano.Update(ent);
            return;
        }

        game.Tick(Transform(player).LocalRotation.GetCardinalDir(), _random);
        if (game.Head.NextFull && comp.SnakeVolume > 0)
            _audio.PlayPvs(SnakeEat, ent, SnakeAudio(comp));

        if (game.GameOver)
        {
            if (comp.SnakeVolume > 0)
                _audio.PlayPvs(SnakeOver, ent, SnakeAudio(comp));
            comp.SnakeOverPhase = 1;
            comp.SnakeNextTick = now;
        }
        else
            comp.SnakeNextTick = now + TimeSpan.FromSeconds((10 - game.Level) / 10.0);
        _nano.Update(ent);
    }

    /// <summary>vg13 save_score(): the PDA's own best and the station's, for this speed and maze.</summary>
    private void SnakeSaveScore(Entity<VgPdaComponent> ent)
    {
        var comp = ent.Comp;
        var (level, maze) = (comp.Snake.Level, comp.SnakeLabyrinth);
        comp.SnakeScores[level, maze] = Math.Max(comp.SnakeScores[level, maze], comp.Snake.Score);
        if (comp.SnakeScores[level, maze] > _snakeScores[level, maze].Score)
            _snakeScores[level, maze] = (comp.SnakeScores[level, maze], comp.Owner ?? "none");
    }

    #endregion
}
