using UnityEngine;
using Unity.Sentis;
using System.Collections.Generic;
using System.Linq;
using System.Collections;
using UnityEngine.XR.Hands;
using UnityEngine.UI;

/// <summary>
/// Detects a "tap" gesture using OpenXR hand tracking for ALL 10 FINGERS.
/// This script is adapted to work with the multi-finger BiLSTM model.
/// </summary>
public class TapDetectorOpenXR : MonoBehaviour
{
    [Header("Model Settings")]
    public ModelAsset modelAsset;
    [Tooltip("The minimum model confidence needed to register a tap.")]
    [Range(0, 1)] public float detectionThreshold = 0.7f;

    [Header("Feedback UI")]
    public GameObject tapIndicator;
    public Slider confidenceSlider;

    // --- Sentis Model ---
    private Worker worker;
    private Model runtimeModel;

    // --- Data Management ---
    private const int WINDOW_SIZE = 25;
    private const int NUM_FEATURES = 90; // 10 fingers * 3 features (pos, vel, accel) * 3 axes (x, y, z)

    private readonly Queue<float[]> featureWindow = new Queue<float[]>();

    // --- State for Feature Calculation ---
    private readonly Dictionary<XRHandJointID, Vector3> lastPositions = new Dictionary<XRHandJointID, Vector3>();
    private readonly Dictionary<XRHandJointID, Vector3> lastVelocities = new Dictionary<XRHandJointID, Vector3>();
    private bool isInitialized = false;

    // --- OpenXR Hand Subsystem ---
    private XRHandSubsystem handSubsystem;
    
    // --- Scaler values for feature normalization ---
    // IMPORTANT: You MUST export these new, larger arrays from your Python notebook and paste them here!
    private readonly float[] scalerMean = new float[NUM_FEATURES]; // Placeholder
    private readonly float[] scalerScale = new float[NUM_FEATURES];  // Placeholder, initialized to 1 to avoid division by zero.

    // Define the order of finger joints to process for EACH hand.
    // This order must match the order used in your Python script.
    private readonly XRHandJointID[] fingerJoints = new[]
    {
        XRHandJointID.ThumbTip, XRHandJointID.IndexTip, XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip
    };

    void Start()
    {
        for(int i = 0; i < NUM_FEATURES; i++) { scalerScale[i] = 1.0f; }

        runtimeModel = ModelLoader.Load(modelAsset);
        worker = new Worker(runtimeModel, BackendType.GPUCompute);

        for (int i = 0; i < WINDOW_SIZE; i++)
        {
            featureWindow.Enqueue(new float[NUM_FEATURES]);
        }
        
        InitializeHandSubsystem();

        if (tapIndicator != null)
        {
            tapIndicator.SetActive(false);
        }
    }

    void InitializeHandSubsystem()
    {
        var subsystems = new List<XRHandSubsystem>();
        SubsystemManager.GetSubsystems(subsystems);
        if (subsystems.Count > 0)
        {
            handSubsystem = subsystems[0];
            Debug.Log("XR Hand Subsystem initialized successfully.");
        }
        else
        {
            Debug.LogError("No XR Hand Subsystem found.");
        }
    }

    void OnDisable()
    {
        worker?.Dispose();
    }

    void Update()
    {
        if (handSubsystem == null) return;

        if (!handSubsystem.leftHand.isTracked || !handSubsystem.rightHand.isTracked)
        {
            isInitialized = false;
            return;
        }
        
        ProcessAllHandData();
    }
    
    private void ProcessAllHandData()
    {
        var currentPositions = new Dictionary<XRHandJointID, Vector3>();
        
        // --- Step 1: Gather current pose data for all 10 fingertips ---
        bool allJointsFound = true;
        
        // Gather Left Hand data
        foreach (var jointId in fingerJoints)
        {
            if (handSubsystem.leftHand.GetJoint(jointId).TryGetPose(out Pose pose))
            {
                currentPositions[jointId] = pose.position;
            }
            else { allJointsFound = false; break; }
        }
        if (!allJointsFound) return;

        // Gather Right Hand data
        foreach (var jointId in fingerJoints)
        {
            // We create a unique ID for the right hand joints for our dictionary
            var rightJointId = (XRHandJointID)((int)jointId + 26); // Right hand joints are offset by 26
            if (handSubsystem.rightHand.GetJoint(jointId).TryGetPose(out Pose pose))
            {
                currentPositions[rightJointId] = pose.position;
            }
            else { allJointsFound = false; break; }
        }
        if (!allJointsFound) return;

        // --- Step 2: Initialize or Calculate Features ---
        if (!isInitialized)
        {
            // Initialize all 10 joints
            foreach(var pair in currentPositions)
            {
                lastPositions[pair.Key] = pair.Value;
                lastVelocities[pair.Key] = Vector3.zero;
            }
            isInitialized = true;
            return;
        }

        float dt = Time.deltaTime;
        if (dt <= 0f) return;

        var currentFeatures = new float[NUM_FEATURES];
        int featureIndex = 0;

        // --- Step 3: Loop through all fingers to calculate and assemble features ---
        // The order of this loop MUST match the order in your Python script.
        
        // LEFT HAND
        foreach (var jointId in fingerJoints)
        {
            Vector3 pos = currentPositions[jointId];
            Vector3 vel = (pos - lastPositions[jointId]) / dt;
            Vector3 accel = (vel - lastVelocities[jointId]) / dt;

            // Add features in order: pos(x,y,z), vel(x,y,z), accel(x,y,z)
            currentFeatures[featureIndex++] = pos.x; currentFeatures[featureIndex++] = pos.y; currentFeatures[featureIndex++] = pos.z;
            currentFeatures[featureIndex++] = vel.x; currentFeatures[featureIndex++] = vel.y; currentFeatures[featureIndex++] = vel.z;
            currentFeatures[featureIndex++] = accel.x; currentFeatures[featureIndex++] = accel.y; currentFeatures[featureIndex++] = accel.z;

            lastPositions[jointId] = pos;
            lastVelocities[jointId] = vel;
        }

        // RIGHT HAND
        foreach (var jointId in fingerJoints)
        {
            var rightJointId = (XRHandJointID)((int)jointId + 26);
            Vector3 pos = currentPositions[rightJointId];
            Vector3 vel = (pos - lastPositions[rightJointId]) / dt;
            Vector3 accel = (vel - lastVelocities[rightJointId]) / dt;

            currentFeatures[featureIndex++] = pos.x; currentFeatures[featureIndex++] = pos.y; currentFeatures[featureIndex++] = pos.z;
            currentFeatures[featureIndex++] = vel.x; currentFeatures[featureIndex++] = vel.y; currentFeatures[featureIndex++] = vel.z;
            currentFeatures[featureIndex++] = accel.x; currentFeatures[featureIndex++] = accel.y; currentFeatures[featureIndex++] = accel.z;

            lastPositions[rightJointId] = pos;
            lastVelocities[rightJointId] = vel;
        }
        
        // --- Step 4: Scale, Window, and Infer ---
        var scaledFeatures = new float[NUM_FEATURES];
        for (int i = 0; i < NUM_FEATURES; i++)
        {
            scaledFeatures[i] = (currentFeatures[i] - scalerMean[i]) / scalerScale[i];
        }

        featureWindow.Dequeue();
        featureWindow.Enqueue(scaledFeatures);

        float[] flatInput = featureWindow.SelectMany(f => f).ToArray();
        using var input = new Tensor<float>(new TensorShape(1, WINDOW_SIZE, NUM_FEATURES), flatInput);

        worker.Schedule(input);
        
        var output = worker.PeekOutput() as Tensor<float>;
        var arr = output.DownloadToArray();
        float prediction = arr[0];

        if (confidenceSlider != null)
        {
            confidenceSlider.value = prediction;
        }

        // --- BUG FIX: Added curly braces {} to contain both actions ---
        if (prediction > detectionThreshold)
        {
            Debug.Log($"TAP DETECTED! Confidence: {prediction:P0}");
            if (tapIndicator != null && !tapIndicator.activeInHierarchy)
            {
                StartCoroutine(ShowTapIndicator());
            }
        }
    }
    
    private IEnumerator ShowTapIndicator()
    {
        tapIndicator.SetActive(true);
        yield return new WaitForSeconds(0.05f);
        tapIndicator.SetActive(false);
    }
}
