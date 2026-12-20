using System;
using System.Collections.Generic;

public static class PowerUpSpawnRules
{
    public static int[] GetPrefabCandidates(IEnumerable<int> category, int current, IEnumerable<int> occupied)
    {
        HashSet<int> used = new HashSet<int>(occupied);
        List<int> alternatives = new List<int>();
        List<int> free = new List<int>();
        bool hasCurrent = false;
        foreach (int index in category)
        {
            if (index == current) { hasCurrent = true; continue; }
            alternatives.Add(index);
            if (!used.Contains(index)) free.Add(index);
        }
        return free.Count > 0 ? free.ToArray() : alternatives.Count > 0 ? alternatives.ToArray() : hasCurrent ? new[] { current } : Array.Empty<int>();
    }

    public static int[] GetFreePoints(int pointCount, int currentPoint, IEnumerable<int> occupiedPoints)
    {
        if (pointCount <= 0)
            return Array.Empty<int>();

        HashSet<int> occupied = new HashSet<int>(occupiedPoints);
        List<int> free = new List<int>();
        for (int i = 0; i < pointCount; i++)
        {
            if (i != currentPoint && !occupied.Contains(i))
                free.Add(i);
        }

        if (free.Count == 0 && currentPoint >= 0 && currentPoint < pointCount && !occupied.Contains(currentPoint))
        {
            free.Add(currentPoint);
        }

        return free.ToArray();
    }
}
