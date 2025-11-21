using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;

public interface IInteractable
{
    string GetName();
    void OnInteract(GameObject by);
}

/// <summary>
/// Simple environment-aware assistant stub:
/// - periodically scans for nearby IInteractable objects
/// - exposes Assist(command) to process commands (hook into AI model here)
/// - highlights a focused object if it has a Highlightable component
/// </summary>
public class AIContextGroq : MonoBehaviour
{
    [Header("Perception")]
    public float perceptionRadius = 6f;
    public LayerMask interactableLayer;
    public float perceptionInterval = 0.5f;

    [Header("Highlight")]
    public Color highlightColor = Color.yellow;
    GameObject focusedObject;

    List<GameObject> perceivedObjects = new List<GameObject>();
    float nextPerceptionTime = 0f;

    void Start()
    {
        // Optional initialization
    }

    void Update()
    {
        if (Time.time >= nextPerceptionTime)
        {
            nextPerceptionTime = Time.time + perceptionInterval;
            PerceiveEnvironment();
        }

        // Check for VR controller input (A button on right controller or X button on left controller)
        var rightHandDevices = new List<InputDevice>();
        InputDevices.GetDevicesAtXRNode(XRNode.RightHand, rightHandDevices);
        
        bool buttonPressed = false;
        foreach (var device in rightHandDevices)
        {
            if (device.TryGetFeatureValue(CommonUsages.primaryButton, out bool primaryButtonValue) && primaryButtonValue)
            {
                buttonPressed = true;
                break;
            }
        }
        
        if (buttonPressed || Input.GetKeyDown(KeyCode.JoystickButton0))
        {
            Debug.Log("VR Controller button pressed - calling Assist");
            Assist("describe environment");
        }
    }

    void PerceiveEnvironment()
    {
        perceivedObjects.Clear();
        Collider[] hits = Physics.OverlapSphere(transform.position, perceptionRadius, interactableLayer);
        foreach (var c in hits)
        {
            perceivedObjects.Add(c.gameObject);
        }

        UpdateFocus();
    }

    void UpdateFocus()
    {
        GameObject newFocus = null;
        float bestDist = float.MaxValue;
        foreach (var go in perceivedObjects)
        {
            float d = Vector3.Distance(transform.position, go.transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                newFocus = go;
            }
        }

        if (focusedObject == newFocus) return;

        // remove highlight from previous
        if (focusedObject != null)
        {
            var h = focusedObject.GetComponent<Highlightable>();
            if (h != null) h.SetHighlight(false, Color.clear);
        }

        focusedObject = newFocus;

        if (focusedObject != null)
        {
            var h = focusedObject.GetComponent<Highlightable>();
            if (h != null) h.SetHighlight(true, highlightColor);
        }
    }

    // Public entry point for AI-driven commands
    public void Assist(string command)
    {
        StartCoroutine(ProcessCommandCoroutine(command));
    }

    IEnumerator ProcessCommandCoroutine(string command)
    {
        Debug.Log("Starting ProcessCommandCoroutine");
        
        // Build a simple context payload: position + list of perceived names/positions
        var context = new
        {
            playerPosition = transform.position,
            perceived = perceivedObjects.ConvertAll(go => new { name = go.name, pos = go.transform.position })
        };

        string url = "http://127.0.0.1:5000/assist";
        string json = JsonUtility.ToJson(new SerializablePayload(command, context));
        
        Debug.Log($"Sending request to AI server: {json}");

        using (UnityWebRequest www = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(json);
            www.uploadHandler = new UploadHandlerRaw(bodyRaw);
            www.downloadHandler = new DownloadHandlerBuffer();
            www.SetRequestHeader("Content-Type", "application/json");

            yield return www.SendWebRequest();

            if (www.result != UnityWebRequest.Result.Success)
            {
                Debug.LogError($"AI request failed: {www.error}");
            }
            else
            {
                string responseJson = www.downloadHandler.text;
                Debug.Log($"Raw AI response: {responseJson}");
                var wrapper = JsonUtility.FromJson<ResponseWrapper>(responseJson);
                Debug.Log($"AI response: {wrapper.response}");
            }
        }

        // Example simple local behavior for a couple of commands:
        if (command.ToLower().Contains("describe"))
        {
            string desc = "Nearby objects:\n";
            foreach (var go in perceivedObjects)
            {
                desc += $"- {go.name} at {go.transform.position}\n";
            }
            Debug.Log(desc);
            yield break;
        }

        if (command.ToLower().StartsWith("pick up") && focusedObject != null)
        {
            // Try to call IInteractable or fallback to Rigidbody grab
            var interact = focusedObject.GetComponent<IInteractable>();
            if (interact != null)
            {
                interact.OnInteract(gameObject);
            }
            else
            {
                var rb = focusedObject.GetComponent<Rigidbody>();
                if (rb != null)
                {
                    rb.isKinematic = true;
                    focusedObject.transform.SetParent(transform);
                    focusedObject.transform.localPosition = Vector3.forward * 1.0f; // hold in front
                }
            }
            Debug.Log($"Picked up {focusedObject.name}");
            yield break;
        }

        // Default fallback: forward to remote AI (pseudo)
        // StartCoroutine(CallRemoteAiService(command, context));
    }

    IEnumerator CallRemoteAiService(string command, object contextPayload)
    {
        string url = "http://127.0.0.1:5000/assist";
        string json = JsonUtility.ToJson(new SerializablePayload(command, contextPayload));

        using (UnityWebRequest www = new UnityWebRequest(url, "POST"))
        {
            byte[] bodyRaw = System.Text.Encoding.UTF8.GetBytes(json);
            www.uploadHandler = new UploadHandlerRaw(bodyRaw);
            www.downloadHandler = new DownloadHandlerBuffer();
            www.SetRequestHeader("Content-Type", "application/json");

            yield return www.SendWebRequest();

            if (www.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("AI request failed: " + www.error);
            }
            else
            {
                string responseJson = www.downloadHandler.text;
                var wrapper = JsonUtility.FromJson<ResponseWrapper>(responseJson);
                Debug.Log("AI response: " + wrapper.response);
            }
        }
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.cyan;
        Gizmos.DrawWireSphere(transform.position, perceptionRadius);
    }
}

// A tiny helper component you can add to objects to support highlighting easily.
// Place this in the same file for quick iteration; factor into its own script later.
[System.Serializable]
public class SerializablePayload
{
    public string command;
    public object context;
    public SerializablePayload(string cmd, object ctx)
    {
        command = cmd;
        context = ctx;
    }
}

[System.Serializable]
public class ResponseWrapper
{
    public string response;
}

public class Highlightable : MonoBehaviour
{
    Renderer[] rends;
    Color originalColor;
    bool highlighted = false;

    void Awake()
    {
        rends = GetComponentsInChildren<Renderer>();
        if (rends.Length > 0) originalColor = rends[0].sharedMaterial.color;
    }

    public void SetHighlight(bool on, Color color)
    {
        if (rends == null) return;
        foreach (var r in rends)
        {
            if (on)
            {
                // naive approach: tint material (for prototype only)
                r.material.color = color;
            }
            else
            {
                r.material.color = originalColor;
            }
        }
        highlighted = on;
    }
}
