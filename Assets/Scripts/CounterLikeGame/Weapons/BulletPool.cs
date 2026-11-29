using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Pool de balas: en vez de crear (Instantiate) y borrar (Destroy) una bala por cada disparo,
/// las balas usadas se APAGAN y se guardan en una fila (Queue). El proximo disparo
/// reusa una de la fila. Crear y destruir objetos es caro y genera basura para el
/// Garbage Collector, que produce tirones (lag spikes).
///
/// Es una clase static: no va en ningun GameObject, se usa directo:
///   Bullet bala = BulletPool.Get(prefab, posicion, rotacion);
///   BulletPool.Return(bala);
///
/// Hay una fila por cada prefab de bala (por si cada arma tiene una bala distinta).
/// </summary>
public static class BulletPool
{
    // prefab de bala -> balas apagadas listas para reusar
    private static Dictionary<Bullet, Queue<Bullet>> pools = new Dictionary<Bullet, Queue<Bullet>>();

    /// <summary>Devuelve una bala lista para usar: reusada si hay, nueva si no.</summary>
    public static Bullet Get(Bullet prefab, Vector3 position, Quaternion rotation)
    {
        Queue<Bullet> queue = GetQueue(prefab);

        // Sacamos balas de la fila hasta encontrar una que siga existiendo
        // (si se cambio de escena, Unity pudo haber borrado algunas).
        while (queue.Count > 0)
        {
            Bullet reused = queue.Dequeue();
            if (reused != null)
            {
                reused.transform.SetPositionAndRotation(position, rotation);
                reused.gameObject.SetActive(true);
                return reused;
            }
        }

        // La fila esta vacia: creamos una nueva y le anotamos de que prefab salio,
        // asi cuando vuelva sabemos en que fila guardarla.
        Bullet created = Object.Instantiate(prefab, position, rotation);
        created.SourcePrefab = prefab;
        return created;
    }

    /// <summary>Apaga la bala y la guarda para reusarla despues (en vez de Destroy).</summary>
    public static void Return(Bullet bullet)
    {
        bullet.gameObject.SetActive(false);

        if (bullet.SourcePrefab == null)
        {
            // No salio del pool (no deberia pasar): la borramos normal.
            Object.Destroy(bullet.gameObject);
            return;
        }

        GetQueue(bullet.SourcePrefab).Enqueue(bullet);
    }

    private static Queue<Bullet> GetQueue(Bullet prefab)
    {
        Queue<Bullet> queue;
        if (!pools.TryGetValue(prefab, out queue))
        {
            queue = new Queue<Bullet>();
            pools.Add(prefab, queue);
        }

        return queue;
    }
}
