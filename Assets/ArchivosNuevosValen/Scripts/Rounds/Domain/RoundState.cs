using System;
using System.Linq;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("Assembly-CSharp")]
[assembly: InternalsVisibleTo("Shooter.Rounds.Tests")]

namespace Shooter.Rounds
{
    public enum RoundPhase { Waiting, Countdown, Playing, RoundEnded, MatchEnded }

    // Pure domain state. No Unity or Photon dependencies.
    internal sealed class RoundState
    {
        public const int TargetScore = 5;
        public readonly int Revision, Number, Deadline, Winner;
        public readonly RoundPhase Phase;
        public readonly int[] Actors, Scores, Alive, Participants;

        public RoundState(int revision, int number, RoundPhase phase, int deadline,
            int winner, int[] actors, int[] scores, int[] alive, int[] participants)
        {
            Revision = revision; Number = number; Phase = phase; Deadline = deadline;
            Winner = winner; Actors = actors; Scores = scores; Alive = alive; Participants = participants;
        }

        public static RoundState Initial => new(0, 0, RoundPhase.Waiting, 0, 0,
            Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>());

        public int ScoreOf(int actor)
        {
            int index = Array.IndexOf(Actors, actor);
            return index < 0 ? 0 : Scores[index];
        }

        public RoundState Advance(int now, int[] connected, int[] reportedDead,
            int countdownMs, int intermissionMs, bool allPrepared = true)
        {
            if (Phase == RoundPhase.MatchEnded) return null;
            connected = connected.Distinct().OrderBy(id => id).ToArray();
            // Retain scores for actors who reconnect with the same actor number.
            int[] actors = Actors.Union(connected).OrderBy(id => id).ToArray();
            int[] scores = actors.Select(ScoreOf).ToArray();

            RoundState Next(RoundPhase phase, int number, int deadline, int winner, int[] alive, int[] participants = null) =>
                new(Revision + 1, number, phase, deadline, winner, actors, scores, alive, participants ?? Participants);

            bool expired = unchecked(now - Deadline) >= 0;
            int[] remaining = Alive.Intersect(connected).ToArray();
            switch (Phase)
            {
                case RoundPhase.Waiting:
                case RoundPhase.RoundEnded:
                    if (Phase == RoundPhase.RoundEnded && !expired) return null;
                    if (connected.Length >= 2)
                        return Next(RoundPhase.Countdown, Number + 1,
                            unchecked(now + countdownMs), 0, connected, connected);
                    if (Phase == RoundPhase.RoundEnded)
                        return Next(RoundPhase.Waiting, Number, 0, 0, Array.Empty<int>(), Array.Empty<int>());
                    return null;

                case RoundPhase.Countdown:
                    if (remaining.Length < 2)
                        return Next(RoundPhase.Waiting, Number, 0, 0, Array.Empty<int>(), Array.Empty<int>());
                    if (expired && allPrepared)
                        return Next(RoundPhase.Playing, Number, 0, 0, remaining);
                    // Do not change the spawn roster during the countdown; departures
                    // are evaluated when entering Playing.
                    return null;

                case RoundPhase.Playing:
                    remaining = remaining.Except(reportedDead).ToArray();
                    if (remaining.Length > 1)
                        return remaining.Length == Alive.Length ? null :
                            Next(RoundPhase.Playing, Number, 0, 0, remaining);
                    int winner = remaining.Length == 1 ? remaining[0] : 0;
                    if (winner != 0)
                    {
                        int index = Array.IndexOf(actors, winner);
                        scores[index]++;
                        if (scores[index] >= TargetScore)
                            return Next(RoundPhase.MatchEnded, Number, 0, winner, remaining);
                    }
                    // Zero survivors: draw, no points.
                    return Next(RoundPhase.RoundEnded, Number,
                        unchecked(now + intermissionMs), winner, remaining);
                default:
                    return null;
            }
        }
    }
}
