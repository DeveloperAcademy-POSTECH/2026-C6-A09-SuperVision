
using UnityEngine;

public class HoldCourse : MonoBehaviour
{
    [Header("Course")]
    [SerializeField] private Transform[] holds;
    [SerializeField] private HandPoseFollower activeHand;

    [Header("Reach Settings")]
    [SerializeField] private float reachRadius = 0.08f;
    [SerializeField] private float dwellTime = 0.4f;

    private int currentHold = 0;
    private float dwellTimer = 0f;
    private bool finished = false;

    private readonly Color inactiveColor =
        new Color(0.38f, 0.45f, 0.55f);

    private readonly Color activeColor =
        new Color(1f, 0.72f, 0.28f);

    private readonly Color completedColor =
        new Color(0.25f, 0.78f, 0.64f);

    private void Start()
    {
        UpdateHoldColors();
    }

    private void Update()
    {
        if (finished || activeHand == null ||
            holds == null || holds.Length == 0)
            return;

        if (currentHold >= holds.Length)
            return;

        if (!activeHand.IsTracked)
        {
            dwellTimer = 0f;
            return;
        }

        Transform target = holds[currentHold];

        if (target == null)
            return;

        float distance = Vector3.Distance(
            activeHand.transform.position,
            target.position
        );

        if (distance <= reachRadius)
        {
            dwellTimer += Time.deltaTime;

            if (dwellTimer >= dwellTime)
                CompleteCurrentHold();
        }
        else
        {
            dwellTimer = 0f;
        }
    }

    private void CompleteCurrentHold()
    {
        Debug.Log(
            $"Hold {currentHold + 1} completed."
        );

        currentHold++;
        dwellTimer = 0f;

        UpdateHoldColors();

        if (currentHold >= holds.Length)
        {
            finished = true;
            Debug.Log("Course completed!");
        }
    }

    private void UpdateHoldColors()
    {
        for (int i = 0; i < holds.Length; i++)
        {
            if (holds[i] == null)
                continue;

            Renderer rend =
                holds[i].GetComponent<Renderer>();

            if (rend == null)
                continue;

            if (i < currentHold)
                rend.material.color = completedColor;
            else if (i == currentHold)
                rend.material.color = activeColor;
            else
                rend.material.color = inactiveColor;
        }
    }
}
