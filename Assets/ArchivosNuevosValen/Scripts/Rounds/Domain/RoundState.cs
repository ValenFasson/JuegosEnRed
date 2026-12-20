using System;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Assembly-CSharp")]
[assembly: InternalsVisibleTo("Shooter.Rounds.Tests")]

namespace Shooter.Rounds
{
    public enum RoundPhase
    {
        Waiting,
        Countdown,
        Playing,
        RoundEnded,
        MatchEnded
    }

    internal sealed class RoundState
    {
        public const int TargetScore = 5;

        public readonly int Revision;
        public readonly int Number;
        public readonly int Deadline;
        public readonly int Winner;

        public readonly RoundPhase Phase;

        public readonly int[] Actors;
        public readonly int[] Scores;
        public readonly int[] Alive;
        public readonly int[] Participants;
        public readonly MatchStatistics Statistics;

        public static RoundState Initial => new RoundState(0, 0, RoundPhase.Waiting, 0, 0, Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>());

        public RoundState(int revision, int number, RoundPhase phase, int deadline, int winner, int[] actors, int[] scores, int[] alive, int[] participants, MatchStatistics statistics = null)
        {
            Revision = revision;
            Number = number;
            Phase = phase;
            Deadline = deadline;
            Winner = winner;

            Actors = actors;
            Scores = scores;
            Alive = alive;
            Participants = participants;
            Statistics = statistics ?? MatchStatistics.Empty(actors.Length);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        internal RoundState DebugWinMatch(int actor)
        {
            if (Phase != RoundPhase.Countdown && Phase != RoundPhase.Playing) return null;
            int index = Array.IndexOf(Actors, actor);
            if (index < 0 || Array.IndexOf(Alive, actor) < 0) return null;

            int[] scores = (int[])Scores.Clone();
            scores[index] = TargetScore;
            return new RoundState(Revision + 1, Number, RoundPhase.MatchEnded, 0, actor,
                Actors, scores, new[] { actor }, Participants, Statistics);
        }
#endif

        public int ScoreOf(int actor)
        {
            int index = Array.IndexOf(Actors, actor);

            return index < 0 ? 0 : Scores[index];
        }

        public RoundState Advance(int now, int[] connected, int[] reportedDead, int countdownMs, int intermissionMs, bool allPrepared = true, IReadOnlyDictionary<int, string> names = null, IReadOnlyDictionary<int, int> killers = null)
        {
            if (Phase == RoundPhase.MatchEnded)
            {
                return null;
            }

            connected = connected.Distinct().OrderBy(id => id).ToArray();

            int[] actors = Actors.Union(connected).OrderBy(id => id).ToArray();
            int[] scores = actors.Select(ScoreOf).ToArray();
            int[] remaining = Alive.Intersect(connected).ToArray();

            bool expired = unchecked(now - Deadline) >= 0;

            int[] eliminated = Phase == RoundPhase.Playing ? Alive.Intersect(reportedDead).ToArray() : Array.Empty<int>();

            MatchStatistics statistics = Statistics.Advance(Actors, actors, names, eliminated, killers, Participants);

            bool rosterChanged = names != null && (!Actors.SequenceEqual(actors) || !Statistics.SameAs(statistics));

            RoundState Next(RoundPhase phase, int number, int deadline, int winner, int[] alive, int[] participants = null)
            {
                return new RoundState(Revision + 1, number, phase, deadline, winner, actors, scores, alive, participants ?? Participants, statistics);
            }

            switch (Phase)
            {
                case RoundPhase.Waiting:
                case RoundPhase.RoundEnded:

                    if (Phase == RoundPhase.RoundEnded && !expired)
                    {
                        return rosterChanged ? Next(Phase, Number, Deadline, Winner, Alive) : null;
                    }

                    if (connected.Length >= 2)
                    {
                        return Next(RoundPhase.Countdown, Number + 1, unchecked(now + countdownMs), 0, connected, connected);
                    }

                    if (Phase == RoundPhase.RoundEnded)
                    {
                        return Next(RoundPhase.Waiting, Number, 0, 0, Array.Empty<int>(), Array.Empty<int>());
                    }

                    return rosterChanged ? Next(Phase, Number, Deadline, Winner, Alive) : null;

                case RoundPhase.Countdown:

                    if (remaining.Length < 2)
                    {
                        return Next(RoundPhase.Waiting, Number, 0, 0, Array.Empty<int>(), Array.Empty<int>());
                    }

                    if (expired && allPrepared)
                    {
                        return Next(RoundPhase.Playing, Number, 0, 0, remaining);
                    }

                    return rosterChanged ? Next(Phase, Number, Deadline, Winner, Alive) : null;

                case RoundPhase.Playing:

                    remaining = remaining.Except(reportedDead).ToArray();

                    if (remaining.Length > 1)
                    {
                        if (remaining.Length == Alive.Length && eliminated.Length == 0)
                        {
                            return rosterChanged ? Next(Phase, Number, Deadline, Winner, Alive) : null;
                        }

                        return Next(RoundPhase.Playing, Number, 0, 0, remaining);
                    }

                    int winner = remaining.Length == 1 ? remaining[0] : 0;

                    if (winner != 0)
                    {
                        int index = Array.IndexOf(actors, winner);

                        scores[index]++;

                        if (scores[index] >= TargetScore)
                        {
                            return Next(RoundPhase.MatchEnded, Number, 0, winner, remaining);
                        }
                    }

                    return Next(RoundPhase.RoundEnded, Number, unchecked(now + intermissionMs), winner, remaining);

                default:

                    return null;
            }
        }
    }
}
