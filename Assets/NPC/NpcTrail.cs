using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// "След из крошек": запоминает, где прошёл игрок, и ведёт NPC по тем же точкам.
/// NavMesh не нужен, а там, где прошёл игрок, пройдёт и NPC.
/// </summary>
public class NpcTrail
{
    private const float PointSpacing = 0.5f;
    private readonly Queue<Vector3> points = new Queue<Vector3>();
    private Vector3 lastPoint;

    public void Clear() => points.Clear();

    /// <summary>Добавить позицию ног игрока (только когда он стоит на земле).</summary>
    public void Record(Vector3 feet)
    {
        if (points.Count > 0 && Vector3.Distance(lastPoint, feet) < PointSpacing)
            return;

        points.Enqueue(feet);
        lastPoint = feet;
    }

    /// <summary>Возвращает новую позицию NPC после шага длиной не больше step.</summary>
    public Vector3 Advance(Vector3 current, float step)
    {
        while (step > 0f && points.Count > 0)
        {
            Vector3 target = points.Peek();
            float distance = Vector3.Distance(current, target);

            if (distance > step)
                return Vector3.MoveTowards(current, target, step);

            current = target;
            step -= distance;
            points.Dequeue();
        }

        return current;
    }
}
