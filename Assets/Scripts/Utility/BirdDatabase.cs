using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Every bird's BirdData. Lives in Resources so anything can reach it through BirdDatabase.Instance,
/// in any scene, without needing a reference set up in the inspector.
/// </summary>
[CreateAssetMenu(fileName = "New Bird Database", menuName = "Birds/Bird Database")]
public class BirdDatabase : ScriptableObject
{
    private const string resourcePath = "BirdDatabase";

    public List<BirdData> birds;

    private static BirdDatabase instance;

    public static BirdDatabase Instance
    {
        get
        {
            if (instance == null)
            {
                instance = Resources.Load<BirdDatabase>(resourcePath);
                if (instance == null)
                    Debug.LogError($"BirdDatabase: no BirdDatabase asset at Resources/{resourcePath}.");
            }
            return instance;
        }
    }

    /// The data for a bird, or null for BirdType.OTHER (random) and birds without any
    public BirdData GetBirdData(BirdType type)
    {
        return birds.Find(bird => bird != null && bird.birdType == type);
    }

    /// Shorthand for BirdDatabase.Instance.GetBirdData
    public static BirdData Get(BirdType type)
    {
        return Instance != null ? Instance.GetBirdData(type) : null;
    }
}
