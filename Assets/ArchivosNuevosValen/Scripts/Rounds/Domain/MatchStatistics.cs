using System;
using System.Collections.Generic;
using System.Linq;

namespace Shooter.Rounds
{
    public readonly struct MatchPlayerResult
    {
        public readonly int Actor;
        public readonly string Name;
        public readonly int Kills;
        public readonly int Deaths;
        public readonly int Score;

        public MatchPlayerResult(int actor, string name, int kills, int deaths, int score)
        {
            Actor = actor;
            Name = name;
            Kills = kills;
            Deaths = deaths;
            Score = score;
        }
    }

    internal sealed class MatchStatistics
    {
        public readonly string[] Names;
        public readonly int[] Kills;
        public readonly int[] Deaths;

        public MatchStatistics(string[] names, int[] kills, int[] deaths)
        {
            Names = names;
            Kills = kills;
            Deaths = deaths;
        }

        public static MatchStatistics Empty(int count)
        {
            return new MatchStatistics(new string[count], new int[count], new int[count]);
        }

        public MatchStatistics Advance(int[] previous, int[] actors, IReadOnlyDictionary<int, string> names, int[] eliminated, IReadOnlyDictionary<int, int> killers, int[] participants)
        {
            string[] nextNames = new string[actors.Length];

            int[] nextKills = new int[actors.Length];
            int[] nextDeaths = new int[actors.Length];

            for (int i = 0; i < actors.Length; i++)
            {
                int actor = actors[i];

                int index = Array.IndexOf(previous, actor);

                if (index >= 0)
                {
                    nextNames[i] = Names[index];
                    nextKills[i] = Kills[index];
                    nextDeaths[i] = Deaths[index];
                }

                if (names != null && names.TryGetValue(actor, out string name) && !string.IsNullOrWhiteSpace(name))
                {
                    nextNames[i] = name;
                }

                nextNames[i] = string.IsNullOrWhiteSpace(nextNames[i]) ? $"Player {actor}" : nextNames[i];
            }

            foreach (int victim in eliminated.Distinct())
            {
                int victimIndex = Array.IndexOf(actors, victim);

                if (victimIndex < 0)
                {
                    continue;
                }

                nextDeaths[victimIndex]++;

                if (killers == null || !killers.TryGetValue(victim, out int killer) || killer == victim || Array.IndexOf(participants, killer) < 0)
                {
                    continue;
                }

                int killerIndex = Array.IndexOf(actors, killer);

                if (killerIndex >= 0)
                {
                    nextKills[killerIndex]++;
                }
            }

            return new MatchStatistics(nextNames, nextKills, nextDeaths);
        }

        public bool SameAs(MatchStatistics other)
        {
            return Names.SequenceEqual(other.Names) && Kills.SequenceEqual(other.Kills) && Deaths.SequenceEqual(other.Deaths);
        }
    }
}
