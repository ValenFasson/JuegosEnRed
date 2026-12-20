using System;
using NUnit.Framework;

namespace Shooter.Rounds.Tests
{
    public sealed class RoundStateTests
    {
        private const int Countdown = 5000;
        private const int Intermission = 4000;

        private static readonly int[] Two = { 1, 2 };
        private static readonly int[] Three = { 1, 2, 3 };
        private static readonly int[] None = Array.Empty<int>();

        private static RoundState StartRound(int[] actors, int now = 0)
        {
            RoundState state = RoundState.Initial.Advance(now, actors, None, Countdown, Intermission);

            return state.Advance(unchecked(now + Countdown), actors, None, Countdown, Intermission);
        }

        [Test]
        public void DebugWinEndsMatchWithoutChangingCombatStatsOrPreviousScores()
        {
            RoundState playing = StartRound(Three);
            RoundState result = playing.DebugWinMatch(2);
            Assert.That(result.Phase, Is.EqualTo(RoundPhase.MatchEnded));
            Assert.That(result.Winner, Is.EqualTo(2));
            Assert.That(result.Revision, Is.EqualTo(playing.Revision + 1));
            Assert.That(result.Scores, Is.EqualTo(new[] { 0, RoundState.TargetScore, 0 }));
            Assert.That(result.Alive, Is.EqualTo(new[] { 2 }));
            Assert.That(result.Statistics, Is.SameAs(playing.Statistics));
            Assert.That(playing.ScoreOf(2), Is.Zero);
            Assert.That(result.DebugWinMatch(2), Is.Null);
        }

        [Test]
        public void DebugWinRequiresALivePlayerAndAnActiveRound()
        {
            Assert.That(RoundState.Initial.DebugWinMatch(1), Is.Null);
            RoundState countdown = RoundState.Initial.Advance(0, Three, None, Countdown, Intermission);
            Assert.That(countdown.DebugWinMatch(1).Winner, Is.EqualTo(1));
            Assert.That(countdown.DebugWinMatch(4), Is.Null);
            RoundState playing = StartRound(Three).Advance(6000, Three, new[] { 1 }, Countdown, Intermission);
            Assert.That(playing.DebugWinMatch(1), Is.Null);
        }

        [Test]
        public void OnePlayerWaits()
        {
            Assert.That(RoundState.Initial.Advance(0, new[] { 1 }, None, Countdown, Intermission), Is.Null);
        }

        [Test]
        public void CountdownUsesServerDeadline()
        {
            RoundState state = RoundState.Initial.Advance(100, Two, None, Countdown, Intermission);

            Assert.That(state.Phase, Is.EqualTo(RoundPhase.Countdown));
            Assert.That(state.Advance(5099, Two, None, Countdown, Intermission), Is.Null);
            Assert.That(state.Advance(5100, Two, None, Countdown, Intermission).Phase, Is.EqualTo(RoundPhase.Playing));
        }

        [Test]
        public void CountdownWaitsUntilAvatarsConfirmSpawn()
        {
            RoundState state = RoundState.Initial.Advance(0, Two, None, Countdown, Intermission);

            Assert.That(state.Advance(5000, Two, None, Countdown, Intermission, false), Is.Null);
            Assert.That(state.Advance(5100, Two, None, Countdown, Intermission, true).Phase, Is.EqualTo(RoundPhase.Playing));
        }

        [Test]
        public void CountdownWaitsForRemainingParticipantsAndKeepsSpawnRoster()
        {
            RoundState state = RoundState.Initial.Advance(0, Three, None, Countdown, Intermission);

            int[] remaining = { 1, 3 };

            Assert.That(state.Advance(5000, remaining, None, Countdown, Intermission, false), Is.Null);

            state = state.Advance(5100, remaining, None, Countdown, Intermission, true);

            Assert.That(state.Phase, Is.EqualTo(RoundPhase.Playing));

            CollectionAssert.AreEqual(remaining, state.Alive);
            CollectionAssert.AreEqual(Three, state.Participants);
        }

        [Test]
        public void CountdownCancelsWhenOnlyOneRemains()
        {
            RoundState state = RoundState.Initial.Advance(0, Two, None, Countdown, Intermission);

            state = state.Advance(100, new[] { 2 }, None, Countdown, Intermission);

            Assert.That(state.Phase, Is.EqualTo(RoundPhase.Waiting));
            Assert.That(state.ScoreOf(2), Is.Zero);
        }

        [Test]
        public void ThreePlayersContinueAfterFirstDeath()
        {
            RoundState state = StartRound(Three).Advance(6000, Three, new[] { 1 }, Countdown, Intermission);

            Assert.That(state.Phase, Is.EqualTo(RoundPhase.Playing));

            CollectionAssert.AreEquivalent(new[] { 2, 3 }, state.Alive);
            CollectionAssert.AreEqual(Three, state.Participants);
        }

        [Test]
        public void DuplicateEliminationDoesNotAwardAnotherPoint()
        {
            RoundState state = StartRound(Two).Advance(6000, Two, new[] { 1, 1 }, Countdown, Intermission);

            Assert.That(state.Winner, Is.EqualTo(2));
            Assert.That(state.ScoreOf(2), Is.EqualTo(1));
            Assert.That(state.Advance(7000, Two, new[] { 1 }, Countdown, Intermission), Is.Null);
        }

        [Test]
        public void FifthVictoryEndsMatch()
        {
            RoundState state = RoundState.Initial;

            int now = 0;

            for (int i = 1; i <= RoundState.TargetScore; i++)
            {
                state = state.Advance(now, Two, None, Countdown, Intermission);

                Assert.That(state.Number, Is.EqualTo(i));

                now += Countdown;

                state = state.Advance(now, Two, None, Countdown, Intermission);

                now++;

                state = state.Advance(now, Two, new[] { 1 }, Countdown, Intermission);

                Assert.That(state.ScoreOf(2), Is.EqualTo(i));
                Assert.That(state.Phase, Is.EqualTo(i == RoundState.TargetScore ? RoundPhase.MatchEnded : RoundPhase.RoundEnded));

                now += Intermission;
            }

            Assert.That(state.Advance(now, Two, None, Countdown, Intermission), Is.Null);
        }

        [Test]
        public void ZeroSurvivorsIsDraw()
        {
            RoundState state = StartRound(Two).Advance(6000, Two, Two, Countdown, Intermission);

            Assert.That(state.Phase, Is.EqualTo(RoundPhase.RoundEnded));
            Assert.That(state.Winner, Is.Zero);
            Assert.That(state.ScoreOf(1) + state.ScoreOf(2), Is.Zero);
        }

        [Test]
        public void LateJoinerWaitsForNextRound()
        {
            RoundState state = StartRound(Two);

            Assert.That(state.Advance(6000, Three, None, Countdown, Intermission), Is.Null);

            state = state.Advance(6001, Three, new[] { 1 }, Countdown, Intermission);

            Assert.That(state.Winner, Is.EqualTo(2));

            state = state.Advance(6001 + Intermission, Three, None, Countdown, Intermission);

            CollectionAssert.AreEqual(Three, state.Alive);
        }

        [Test]
        public void DepartureDuringCombatCountsAsElimination()
        {
            RoundState state = StartRound(Two).Advance(6000, new[] { 2 }, None, Countdown, Intermission);

            Assert.That(state.Winner, Is.EqualTo(2));
            Assert.That(state.ScoreOf(2), Is.EqualTo(1));

            state = state.Advance(10000, new[] { 2 }, None, Countdown, Intermission);

            Assert.That(state.Phase, Is.EqualTo(RoundPhase.Waiting));
            Assert.That(state.ScoreOf(2), Is.EqualTo(1));
        }

        [Test]
        public void CountdownSurvivesSignedTimestampWrap()
        {
            int now = int.MaxValue - 1000;

            RoundState state = StartRound(Two, now);

            Assert.That(state.Phase, Is.EqualTo(RoundPhase.Playing));
        }

        [Test]
        public void RevisionIncrementsWithoutMutatingPreviousSnapshot()
        {
            RoundState before = StartRound(Two);
            RoundState after = before.Advance(6000, Two, new[] { 1 }, Countdown, Intermission);

            Assert.That(after.Revision, Is.EqualTo(before.Revision + 1));
            Assert.That(before.ScoreOf(2), Is.Zero);

            CollectionAssert.AreEqual(Two, before.Alive);
        }

        [Test]
        public void NewMatchResetsScores()
        {
            RoundState previousMatch = StartRound(Two).Advance(6000, Two, new[] { 1 }, Countdown, Intermission);

            RoundState newMatch = RoundState.Initial;

            Assert.That(previousMatch.ScoreOf(2), Is.EqualTo(1));
            Assert.That(newMatch.ScoreOf(1), Is.Zero);
            Assert.That(newMatch.ScoreOf(2), Is.Zero);
            Assert.That(newMatch.Phase, Is.EqualTo(RoundPhase.Waiting));
        }

        [Test]
        public void NewMatchStartsFromFirstRound()
        {
            RoundState state = RoundState.Initial.Advance(0, Two, None, Countdown, Intermission);

            Assert.That(state.Number, Is.EqualTo(1));
            Assert.That(state.Phase, Is.EqualTo(RoundPhase.Countdown));
        }

        [Test]
        public void NextRoundPreservesMatchScores()
        {
            RoundState state = StartRound(Two).Advance(6000, Two, new[] { 1 }, Countdown, Intermission);

            state = state.Advance(6000 + Intermission, Two, None, Countdown, Intermission);

            Assert.That(state.Number, Is.EqualTo(2));
            Assert.That(state.ScoreOf(2), Is.EqualTo(1));
            Assert.That(state.Phase, Is.EqualTo(RoundPhase.Countdown));

            CollectionAssert.AreEqual(Two, state.Alive);
        }

        [Test]
        public void StatisticsCountUniqueDeathsAndAttributedKills()
        {
            RoundState before = StartRound(Three);

            var killers = new System.Collections.Generic.Dictionary<int, int> { { 1, 2 } };

            RoundState after = before.Advance(6000, Three, new[] { 1, 1 }, Countdown, Intermission, true, null, killers);

            Assert.That(after.Statistics.Deaths[0], Is.EqualTo(1));
            Assert.That(after.Statistics.Kills[1], Is.EqualTo(1));

            Assert.That(after.Advance(6001, Three, new[] { 1 }, Countdown, Intermission, true, null, killers), Is.Null);
        }

        [Test]
        public void TestEliminationDoesNotInventAKiller()
        {
            RoundState after = StartRound(Two).Advance(6000, Two, new[] { 1 }, Countdown, Intermission);

            Assert.That(after.Statistics.Deaths[0], Is.EqualTo(1));
            Assert.That(after.Statistics.Kills[1], Is.Zero);
            Assert.That(after.ScoreOf(2), Is.EqualTo(1));
        }

        [Test]
        public void LateJoinerIsRegisteredWithoutJoiningCurrentRound()
        {
            RoundState before = StartRound(Two);

            var names = new System.Collections.Generic.Dictionary<int, string> { { 1, "One" }, { 2, "Two" }, { 3, "Three" } };

            RoundState after = before.Advance(6000, Three, None, Countdown, Intermission, true, names);

            CollectionAssert.Contains(after.Actors, 3);
            CollectionAssert.DoesNotContain(after.Participants, 3);
            Assert.That(after.Statistics.Names[2], Is.EqualTo("Three"));
        }

        [Test]
        public void DisconnectionDoesNotCreateDeathOrKill()
        {
            RoundState after = StartRound(Two).Advance(6000, new[] { 2 }, None, Countdown, Intermission);

            Assert.That(after.Statistics.Deaths[0], Is.Zero);
            Assert.That(after.Statistics.Kills[1], Is.Zero);
        }

    }
}
