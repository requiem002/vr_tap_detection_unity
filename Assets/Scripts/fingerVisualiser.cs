using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR.Hands;

public class FingerAxisVisualizer : MonoBehaviour
{
    public Handedness trackedHand = Handedness.Right;
    public Slider xSlider, ySlider, zSlider;


    // Axis ranges for mapping to slider 0–1
    public Vector3 minRange = new Vector3(-0.2f, -0.2f, -0.2f);
    public Vector3 maxRange = new Vector3(0.5f, 0.5f, 0.5f);

    private XRHandSubsystem handSubsystem;

    void Start()
    {
        var subsystems = new System.Collections.Generic.List<XRHandSubsystem>();
        SubsystemManager.GetSubsystems(subsystems);
        if (subsystems.Count > 0)
            handSubsystem = subsystems[0];
    }

    void Update()
    {
        if (handSubsystem == null || !handSubsystem.running) return;

        var hand = (trackedHand == Handedness.Left) ? handSubsystem.leftHand : handSubsystem.rightHand;
        if (!hand.isTracked) return;

        var indexTip = hand.GetJoint(XRHandJointID.IndexTip);
        if (!indexTip.TryGetPose(out Pose pose)) return;

        //Debug.Log($"Pose world: X={pose.position.x:F3}, Y={pose.position.y:F3}, Z={pose.position.z:F3}");
        Vector3 localPos = Camera.main.transform.InverseTransformPoint(pose.position);
        //Debug.Log($"Pose local to head: X={localPos.x:F3}, Y={localPos.y:F3}, Z={localPos.z:F3}");

        Vector3 p = pose.position;

        if (xSlider) xSlider.value = Mathf.InverseLerp(minRange.x, maxRange.x, localPos.x);
        if (ySlider) ySlider.value = Mathf.InverseLerp(minRange.y, maxRange.y, localPos.y);
        if (zSlider) zSlider.value = Mathf.InverseLerp(minRange.z, maxRange.z, localPos.z);
    }
}
