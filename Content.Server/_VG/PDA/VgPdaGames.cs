// SPDX-License-Identifier: AGPL-3.0-or-later
using System.Linq;
using Robust.Shared.Random;

namespace Content.Server._VG.PDA;

/// <summary>vg13 /datum/mine_tile.</summary>
public sealed class VgMineTile
{
    public int X = 1;
    public int Y = 1;
    public bool Selected;
    public bool Dug;
    public bool Mined;

    /// <summary>1 a red flag, 2 a question mark.</summary>
    public int Flagged;
    public int Num;
}

/// <summary>vg13 /datum/minesweeper_game (PDA/apps/games/minesweeper.dm, by Deity Link, after Winmine95).</summary>
public sealed class VgMinesweeperGame
{
    public List<VgMineTile> Tiles = new();
    public bool GameOver;
    public int Columns = 8;
    public int Rows = 8;
    public int InitialMines = 10;
    public string Difficulty = "beginner";
    public int MineCount;

    /// <summary>When the first tile was dug.</summary>
    public TimeSpan Timer;

    /// <summary>The seconds it took, once over.</summary>
    public int EndTimer;
    public int Holes;
    public string Face = "normal";

    public VgMinesweeperGame()
    {
        Reset();
    }

    /// <summary>vg13 reset_game().</summary>
    public void Reset()
    {
        GameOver = false;
        Face = "normal";
        EndTimer = 0;
        Timer = TimeSpan.Zero;
        MineCount = 0;
        Holes = 0;
        Tiles = new List<VgMineTile>();
        for (var y = 1; y <= Rows; y++)
        {
            for (var x = 1; x <= Columns; x++)
            {
                Tiles.Add(new VgMineTile { X = x, Y = y });
            }
        }
    }

    public VgMineTile? At(int x, int y) => x < 1 || x > Columns || y < 1 || y > Rows ? null : Tiles[(y - 1) * Columns + x - 1];

    /// <summary>vg13 game_start(): the mines go anywhere but under the first tile, which is then dug.</summary>
    public void Start(VgMineTile first, IRobustRandom random, TimeSpan now)
    {
        first.Selected = true;
        Timer = now;
        while (MineCount < InitialMines)
        {
            var tile = random.Pick(Tiles);
            if (tile.Mined || tile.Selected)
                continue;
            tile.Mined = true;
            MineCount++;
        }
        Dig(first, now);
    }

    public int Seconds(TimeSpan now) => Math.Min(999, (int) (now - Timer).TotalSeconds);

    /// <summary>vg13 dig_tile(): the first click selects a tile, the second digs it; an empty one digs those around it.</summary>
    public void Dig(VgMineTile start, TimeSpan now)
    {
        if (start.Dug)
            return;
        if (!start.Selected)
        {
            foreach (var other in Tiles)
            {
                other.Selected = false;
            }
            start.Selected = true;
            Face = "fear";
            return;
        }

        var queue = new Queue<VgMineTile>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var tile = queue.Dequeue();
            if (tile.Dug || tile.Flagged == 1)
                continue;
            tile.Selected = false;
            if (tile == start)
                Face = "normal";
            tile.Dug = true;
            if (tile.Mined)
            {
                Face = "dead";
                EndTimer = Seconds(now);
                GameOver = true;
            }
            else
            {
                Holes++;
                if (MineCount + Holes == Tiles.Count)
                {
                    foreach (var other in Tiles)
                    {
                        if (other.Mined)
                            other.Flagged = 1;
                    }
                    Face = "win";
                    EndTimer = Seconds(now);
                    GameOver = true;
                }
            }

            var neighbours = new List<VgMineTile>();
            for (var dx = -1; dx <= 1; dx++)
            {
                for (var dy = -1; dy <= 1; dy++)
                {
                    if (At(tile.X + dx, tile.Y + dy) is not { } near)
                        continue;
                    if (near.Mined)
                        tile.Num++;
                    else if (near != tile)
                        neighbours.Add(near);
                }
            }
            if (tile.Num == 0)
            {
                foreach (var near in neighbours)
                {
                    queue.Enqueue(near);
                }
            }
        }
    }

    /// <summary>vg13 set_difficulty(); custom takes its own numbers, clamped as vg13 clamps them.</summary>
    public void SetDifficulty(string choice, int columns = 8, int rows = 8, int mines = 10)
    {
        switch (choice)
        {
            case "beginner":
                (Rows, Columns, InitialMines) = (8, 8, 10);
                break;
            case "intermediate":
                (Rows, Columns, InitialMines) = (16, 16, 40);
                break;
            case "expert":
                (Rows, Columns, InitialMines) = (16, 30, 99);
                break;
            case "custom":
                Columns = Math.Clamp(columns, 8, 30);
                Rows = Math.Clamp(rows, 8, 24);
                InitialMines = Math.Clamp(mines, 10, (Columns - 1) * (Rows - 1));
                break;
            default:
                return;
        }
        Difficulty = choice;
        Reset();
    }
}

/// <summary>vg13 /datum/snake and its kinds: a piece of the snake, an egg, a bonus or a wall.</summary>
public sealed class VgSnakePart
{
    public int X = 10;
    public int Y = 5;
    public int Life = 7;
    public Direction Dir = Direction.East;
    public bool IsFull;
    public bool Flicking;

    // head
    public bool OpenMouth;
    public bool NextFull;

    // body
    public Direction? Corner;

    // bonus
    public int BonusType = 1;
}

/// <summary>vg13 /datum/snake_game (PDA/apps/games/snake.dm, by Deity Link, after the Nokia 3310's Snake II).</summary>
public sealed class VgSnakeGame
{
    public const int Width = 20;
    public const int Height = 9;

    public int Level = 1;
    public int Score;

    /// <summary>Eggs eaten since the last bonus was eaten or went away.</summary>
    public int EggsEaten;
    public Direction? LastInput;
    public bool GameOver;
    public bool Gyroscope;
    public int Labyrinth;

    public VgSnakePart Head = new();
    public VgSnakePart Egg = new();
    public VgSnakePart Bonus = new() { Life = 0 };
    public List<VgSnakePart> Parts = new();
    public HashSet<(int X, int Y)> Walls = new();

    /// <summary>vg13 game_start().</summary>
    public void Start()
    {
        GameOver = false;
        Head = new VgSnakePart();
        Parts = new List<VgSnakePart>();
        for (var i = 6; i > 0; i--)
        {
            Parts.Add(new VgSnakePart { X = i + 3, Life = i });
        }
        Egg = new VgSnakePart { X = 15 };
        Bonus = new VgSnakePart { Life = 0 };
        EggsEaten = 0;
        Score = 0;
        LastInput = null;

        void Shift(int dx, int? y)
        {
            foreach (var part in Parts.Append(Head))
            {
                part.X += dx;
                part.Y = y ?? part.Y;
            }
        }

        switch (Labyrinth)
        {
            case 3:
                Shift(5, 6);
                (Egg.X, Egg.Y) = (3, 6);
                break;
            case 4:
                Shift(8, null);
                Egg.X = 3;
                break;
            case 6:
                Shift(8, 6);
                (Egg.X, Egg.Y) = (3, 6);
                break;
            case 7:
                Shift(0, 6);
                Egg.Y = 6;
                break;
        }
    }

    private static (int X, int Y) Step(int x, int y, Direction dir)
    {
        switch (dir)
        {
            case Direction.North: y++; break;
            case Direction.South: y--; break;
            case Direction.East: x++; break;
            case Direction.West: x--; break;
        }
        if (x > Width) x = 1;
        if (x < 1) x = Width;
        if (y > Height) y = 1;
        if (y < 1) y = Height;
        return (x, y);
    }

    /// <summary>vg13 game_tick(): one step. <paramref name="facing"/> steers when the gyroscope is on.</summary>
    public void Tick(Direction facing, IRobustRandom random)
    {
        var body = new VgSnakePart { X = Head.X, Y = Head.Y, Life = Head.Life };
        Parts.Add(body);
        if (Head.NextFull)
        {
            body.IsFull = true;
            Head.NextFull = false;
        }

        if (Gyroscope)
            LastInput = facing;

        var oldDir = Head.Dir;
        if (LastInput is { } input && input != Head.Dir.GetOpposite())
        {
            if (Head.Dir != input)
                body.Corner = Head.Dir;
            Head.Dir = input;
        }
        LastInput = null;
        body.Dir = Head.Dir;

        var next = Step(Head.X, Head.Y, Head.Dir);
        var after = Step(next.X, next.Y, Head.Dir);

        if (Parts.Any(b => b.Life > 0 && b.X == next.X && b.Y == next.Y) || Walls.Contains(next))
        {
            GameOver = true;
            Head.Dir = oldDir;
            Parts.Remove(body);
            return;
        }

        bool OnBonus((int X, int Y) at) => Bonus.Life > 0 && (Bonus.X == at.X || Bonus.X + 1 == at.X) && Bonus.Y == at.Y;

        var hunger = false;
        if (Egg.X == next.X && Egg.Y == next.Y)
        {
            EatEgg(next, random);
            Head.NextFull = true;
        }
        if (Egg.X == after.X && Egg.Y == after.Y)
            hunger = true;
        if (OnBonus(next))
        {
            // vg13 eat_bonus().
            Score += Bonus.Life * 2 * Level;
            Bonus.Life = 0;
            EggsEaten = 0;
            Head.NextFull = true;
        }
        if (OnBonus(after))
            hunger = true;
        Head.OpenMouth = hunger;

        if (Bonus.Life > 0 && --Bonus.Life == 0)
            EggsEaten = 0;

        foreach (var part in Parts)
        {
            part.Life--;
        }
        Parts.RemoveAll(p => p.Life <= 0);

        (Head.X, Head.Y) = next;
        if (Score >= 9999)
            GameOver = true;
    }

    private bool Taken(int x, int y)
    {
        return Walls.Contains((x, y)) || Parts.Any(b => b.Life > 0 && b.X == x && b.Y == y) || Head.X == x && Head.Y == y;
    }

    /// <summary>vg13 eat_egg(): everything grows, and the next egg goes somewhere free; the fifth brings a bonus.</summary>
    private void EatEgg((int X, int Y) next, IRobustRandom random)
    {
        Head.Life++;
        foreach (var part in Parts)
        {
            part.Life++;
        }
        Score += Level;

        var spots = new List<(int, int)>();
        for (var x = 1; x <= Width; x++)
        {
            for (var y = 1; y <= Height; y++)
            {
                if (Taken(x, y) || (x, y) == next || Bonus.Life > 0 && (Bonus.X == x || Bonus.X + 1 == x) && Bonus.Y == y)
                    continue;
                spots.Add((x, y));
            }
        }
        if (spots.Count == 0)
        {
            GameOver = true;
            return;
        }
        (Egg.X, Egg.Y) = random.Pick(spots);
        if (++EggsEaten == 5)
            SpawnBonus(random);
    }

    /// <summary>vg13 spawn_bonus(): two spots wide, twenty steps to live.</summary>
    private void SpawnBonus(IRobustRandom random)
    {
        Bonus.BonusType = random.Next(1, 7);
        var spots = new List<(int, int)>();
        for (var x = 1; x < Width; x++)
        {
            for (var y = 1; y <= Height; y++)
            {
                if (Taken(x, y) || Taken(x + 1, y) || Egg.Y == y && (Egg.X == x || Egg.X == x + 1))
                    continue;
                spots.Add((x, y));
            }
        }
        if (spots.Count == 0)
        {
            EggsEaten = 4;
            return;
        }
        (Bonus.X, Bonus.Y) = random.Pick(spots);
        Bonus.Life = 20;
    }

    /// <summary>vg13 set_labyrinth(): the seven mazes.</summary>
    public void SetLabyrinth(int type)
    {
        Walls = new HashSet<(int, int)>();
        Labyrinth = type;

        void Row(int y, int from = 1, int to = Width, int skip = 0)
        {
            for (var x = from; x <= to; x++)
            {
                if (x != skip)
                    Walls.Add((x, y));
            }
        }

        void Column(int x, int from, int to, int skip = 0)
        {
            for (var y = from; y <= to; y++)
            {
                if (y != skip)
                    Walls.Add((x, y));
            }
        }

        switch (type)
        {
            case 1:
                Row(1);
                Row(9);
                Column(1, 2, 8);
                Column(20, 2, 8);
                break;
            case 2:
                foreach (var wall in new[] { (1, 1), (2, 1), (1, 2), (20, 1), (19, 1), (20, 2), (1, 9), (1, 8), (2, 9), (20, 9), (19, 9), (20, 8) })
                {
                    Walls.Add(wall);
                }
                Row(4, 9, 12);
                Row(6, 9, 12);
                break;
            case 3:
                Row(3, 1, 10);
                Row(7, 11, 20);
                Column(12, 1, 5);
                Column(9, 5, 9);
                break;
            case 4:
                Row(1);
                Row(9);
                Column(1, 2, 8, 5);
                Column(20, 2, 8, 5);
                Column(8, 3, 7);
                Column(13, 3, 7);
                break;
            case 5:
                Row(3);
                Row(6, skip: 10);
                Row(9, 1, 17, 4);
                foreach (var wall in new[] { (1, 8), (9, 7), (9, 8), (11, 1), (11, 2) })
                {
                    Walls.Add(wall);
                }
                break;
            case 6:
                Row(5);
                Column(11, 1, 9, 5);
                break;
            case 7:
                Row(5);
                Column(5, 1, 4);
                Column(16, 1, 4);
                break;
        }
    }
}

/// <summary>vg13 /datum/pda_app/spesspets: the virtual pet's state.</summary>
public sealed class VgSpessPet
{
    /// <summary>vg13 game_state: 0 first startup, 1 egg chosen, 2 hatched, 3 dead.</summary>
    public int State;

    public string Name = "Ianitchi";
    public int Level;
    public float Exp;
    public string Race = "Corgegg";

    /// <summary>Seconds since the egg was chosen.</summary>
    public int Hatching;

    // vg13 never makes a pet hungry or dirty; the states and their buttons are kept as it has them.
    public bool Hungry;
    public bool Dirty;

    /// <summary>Seconds hurt; at 600 the pet dies.</summary>
    public int Hurt;

    /// <summary>Seconds left of being happy, at work, asleep.</summary>
    public int Happy;
    public int AtWork;
    public int Sleeping;

    /// <summary>vg13 last_spoken: the line under the picture. With <see cref="SpokenBy"/> the pet says it.</summary>
    public string Spoken = "Corgegg";
    public bool SpokenBy;
    public bool SpokenItalic;

    /// <summary>vg13 walk_target: the name of the area the pet wants to see.</summary>
    public string? WalkTarget;
    public TimeSpan WalkStart;

    public int TotalHappiness;
    public int TotalHunger;
    public int TotalDirty;
    public int WalkCompleted;

    public int NextCoin;
    public int Coins;

    /// <summary>vg13 challenged and visited: when each other pet's PDA was last fought or met.</summary>
    public Dictionary<EntityUid, TimeSpan> Challenged = new();
    public Dictionary<EntityUid, TimeSpan> Visited = new();

    /// <summary>The name is being asked for (vg13's input dialog).</summary>
    public bool Naming;

    public TimeSpan NextTick;

    public void Say(string text, bool pet = false, bool italic = false)
    {
        Spoken = text;
        SpokenBy = pet;
        SpokenItalic = italic;
    }
}
