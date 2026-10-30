
using System.Collections;
using UnityEngine;
using SuperVision.Climbing;

public class ClimbingPresentationController : MonoBehaviour
{
    public enum PresentationMode
    {
        FadeSections,
        DownScroll,
        RotatingSphere
    }

    [Header("Common")]
    [SerializeField] private SwiftReachCourse course;
    [SerializeField] private PresentationMode mode;
    [SerializeField] private float duration = 1.0f;

    [Header("A - Fade Sections")]
    [SerializeField] private GameObject[] sections;
    [SerializeField] private int holdsPerSection = 3;

    [Header("B - Down Scroll")]
    [SerializeField] private Transform scrollHolds;
    [SerializeField] private float downStep = 0.16f;

    [Header("C - Rotating Sphere")]
    [SerializeField] private Transform spherePivot;
    [SerializeField] private float degreesPerHold = 35f;

    private int activeSection = 0;
    private bool transitioning;

    private void Awake()
    {
        if (mode != PresentationMode.FadeSections)
            return;

        // 시작할 때 첫 섹션만 표시
        for (int i = 0; i < sections.Length; i++)
        {
            if (sections[i] != null)
                sections[i].SetActive(i == 0);
        }
    }

    // Used only when restarting Level_Fade in place: reload would create a
    // duplicate XR rig, which is currently persisted by PersistentXRRoot.
    public void ResetFadeForNewRun()
    {
        if (mode != PresentationMode.FadeSections)
            return;

        StopAllCoroutines();
        transitioning = false;
        activeSection = 0;
        if (sections != null)
        {
            for (int i = 0; i < sections.Length; i++)
            {
                if (sections[i] == null) continue;
                SetAlpha(sections[i], 1f);
                sections[i].SetActive(i == 0);
            }
        }
        if (course != null)
            course.PauseEvaluation = false;
    }

    private void OnEnable()
    {
        // LevelManager에 함께 붙어 있다면 자동으로 찾기
        if (course == null)
            course = GetComponent<SwiftReachCourse>();

        if (course == null)
        {
            Debug.LogError(
                "[Presentation] SwiftReachCourse not assigned!",
                this
            );
            return;
        }

        course.HoldCompleted += OnHoldCompleted;

        Debug.Log(
            $"[Presentation] Event subscribed. Mode={mode}",
            this
        );
    }


    private void OnDisable()
    {
        if (course != null)
        {
            course.HoldCompleted -= OnHoldCompleted;
            course.PauseEvaluation = false;
        }
    }

    
    private void OnHoldCompleted(int completedIndex)
    {
        Debug.Log(
            $"[Presentation] Event received! " +
            $"Hold={completedIndex + 1}, Mode={mode}, " +
            $"Finished={course != null && course.IsFinished}"
        );

        if (transitioning || course == null)
            return;

        switch (mode)
        {
            case PresentationMode.FadeSections:

                int completedCount = course.CompletedHoldCount;

                if (holdsPerSection <= 0)
                {
                    Debug.LogError(
                        "[Presentation] Invalid holdsPerSection"
                    );
                    return;
                }

                if (completedCount % holdsPerSection != 0)
                {
                    Debug.Log(
                        "[Presentation] Waiting for section end."
                    );
                    return;
                }

                int nextSection =
                    completedCount / holdsPerSection;

                if (sections == null ||
                    nextSection >= sections.Length)
                {
                    Debug.Log(
                        "[Presentation] No next section."
                    );
                    return;
                }

                Debug.Log(
                    $"[Presentation] Fade to section {nextSection + 1}"
                );

                StartCoroutine(ChangeSection(nextSection));
                break;

            case PresentationMode.DownScroll:

                if (scrollHolds == null)
                {
                    Debug.LogError(
                        "[Presentation] ScrollHolds not assigned!"
                    );
                    return;
                }

                Debug.Log("[Presentation] Starting scroll");
                StartCoroutine(ScrollDown());
                break;

            case PresentationMode.RotatingSphere:

                if (spherePivot == null)
                {
                    Debug.LogError(
                        "[Presentation] SpherePivot not assigned!"
                    );
                    return;
                }

                Debug.Log("[Presentation] Starting rotation");
                StartCoroutine(RotateSphere());
                break;
        }
    }


    // 공통 애니메이션 보간값
    private float Ease(float t)
    {
        return Mathf.SmoothStep(0f, 1f, t);
    }

    // A. 섹션 페이드 전환
    private IEnumerator ChangeSection(int nextIndex)
    {
        transitioning = true;
        course.PauseEvaluation = true;

        GameObject oldSection = sections[activeSection];
        GameObject newSection = sections[nextIndex];

        float half = Mathf.Max(0.05f, duration * 0.5f);

        yield return Fade(oldSection, 1f, 0f, half);

        oldSection.SetActive(false);
        newSection.SetActive(true);

        SetAlpha(newSection, 0f);

        yield return Fade(newSection, 0f, 1f, half);

        activeSection = nextIndex;
        FinishTransition();
    }

    private IEnumerator Fade(
        GameObject section,
        float startAlpha,
        float endAlpha,
        float seconds)
    {
        float time = 0f;

        while (time < seconds)
        {
            time += Time.deltaTime;

            float t = Ease(
                Mathf.Clamp01(time / seconds)
            );

            SetAlpha(
                section,
                Mathf.Lerp(startAlpha, endAlpha, t)
            );

            yield return null;
        }

        SetAlpha(section, endAlpha);
    }

    private void SetAlpha(GameObject section, float alpha)
    {
        if (section == null)
            return;

        Renderer[] renderers =
            section.GetComponentsInChildren<Renderer>(true);

        foreach (Renderer rend in renderers)
        {
            HoldFeedbackController feedback =
                rend.GetComponentInParent<HoldFeedbackController>();
            if (feedback != null && feedback.OwnsVisualRenderer(rend))
            {
                feedback.SetPresentationAlpha(alpha);
                continue;
            }

            Material material = rend.material;

            if (!material.HasProperty("_BaseColor"))
                continue;

            Color color =
                material.GetColor("_BaseColor");

            color.a = alpha;

            material.SetColor("_BaseColor", color);
        }
    }

    // B. 홀드 전체를 아래로 이동
    private IEnumerator ScrollDown()
    {
        transitioning = true;
        course.PauseEvaluation = true;

        Vector3 start = scrollHolds.localPosition;
        Vector3 end = start + Vector3.down * downStep;

        float time = 0f;
        float seconds = Mathf.Max(0.05f, duration);

        while (time < seconds)
        {
            time += Time.deltaTime;

            float t = Ease(
                Mathf.Clamp01(time / seconds)
            );

            scrollHolds.localPosition =
                Vector3.Lerp(start, end, t);

            yield return null;
        }

        scrollHolds.localPosition = end;

        FinishTransition();
    }

    // C. 구를 일정 각도 회전
    private IEnumerator RotateSphere()
    {
        transitioning = true;
        course.PauseEvaluation = true;

        Quaternion start = spherePivot.localRotation;

        Quaternion end = start *
            Quaternion.Euler(-degreesPerHold, 0f, 0f);

        float time = 0f;
        float seconds = Mathf.Max(0.05f, duration);

        while (time < seconds)
        {
            time += Time.deltaTime;

            float t = Ease(
                Mathf.Clamp01(time / seconds)
            );

            spherePivot.localRotation =
                Quaternion.Slerp(start, end, t);

            yield return null;
        }

        spherePivot.localRotation = end;

        FinishTransition();
    }

    private void FinishTransition()
    {
        course.PauseEvaluation = false;
        transitioning = false;
    }
}
