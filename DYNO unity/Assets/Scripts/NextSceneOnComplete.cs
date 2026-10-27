
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

public class NextSceneOnComplete : MonoBehaviour
{
    [SerializeField] private SwiftReachCourse course;

    [SerializeField] private string nextSceneName =
        "Level_Scroll";

    [SerializeField] private float transitionDelay = 2f;

    private bool isLoading;

    private void OnEnable()
    {
        if (course == null)
            course = GetComponent<SwiftReachCourse>();

        if (course != null)
            course.HoldCompleted += OnHoldCompleted;
    }

    private void OnDisable()
    {
        if (course != null)
            course.HoldCompleted -= OnHoldCompleted;
    }

    private void OnHoldCompleted(int completedIndex)
    {
        if (course == null ||
            !course.IsFinished ||
            isLoading)
            return;

        if (string.IsNullOrWhiteSpace(nextSceneName))
        {
            Debug.Log("[Scene] Final level completed.");
            return;
        }

        StartCoroutine(LoadNextScene());
    }

    private IEnumerator LoadNextScene()
    {
        isLoading = true;

        Debug.Log(
            $"[Scene] Preparing to load {nextSceneName}"
        );

        yield return new WaitForSeconds(
            Mathf.Max(0f, transitionDelay)
        );

        if (!Application.CanStreamedLevelBeLoaded(nextSceneName))
        {
            Debug.LogError(
                $"[Scene] {nextSceneName} is not in Scene List."
            );
            isLoading = false;
            yield break;
        }

        Debug.Log($"[Scene] Loading {nextSceneName}");

        yield return SceneManager.LoadSceneAsync(
            nextSceneName,
            LoadSceneMode.Single
        );
    }
}
