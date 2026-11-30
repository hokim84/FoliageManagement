using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[ExecuteAlways]
public class LightPropertiesTarget : MonoBehaviour
{
    public static Light Instance;

    void OnEnable()
    {
        Instance = GetComponent<Light>();
    }
}
