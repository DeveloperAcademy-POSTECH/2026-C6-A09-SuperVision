using UnityEngine;

namespace SuperVision.Climbing
{
    /// <summary>
    /// Connects the EXISTING SwiftReachCourse to per-hold feedback.
    /// The course owns completion and selects the required hand for each step.
    /// Put this component on the same LevelManager as SwiftReachCourse.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(200)]
    public sealed class HoldCourseFeedbackBinder : MonoBehaviour
    {
        [SerializeField] private SwiftReachCourse course;

        private HoldFeedbackController[] feedback;
        private bool subscribed;

        private void OnEnable()
        {
            if (course == null)
                course = GetComponent<SwiftReachCourse>();
            if (course == null)
                course = FindFirstObjectByType<SwiftReachCourse>();
            Bind();
        }

        private void Start()
        {
            // Scene starts may initialize XR tracking after OnEnable.
            if (course == null || feedback == null)
                Bind();
        }

        private void OnDisable()
        {
            if (subscribed && course != null)
            {
                course.HoldCompleted -= OnHoldCompleted;
                course.RunReset -= ResetFeedback;
            }
            subscribed = false;
        }

        [ContextMenu("Rebind Hold Feedback")]
        public void Bind()
        {
            if (course == null)
                course = GetComponent<SwiftReachCourse>();
            if (course == null)
                return;

            if (!subscribed)
            {
                course.HoldCompleted += OnHoldCompleted;
                course.RunReset += ResetFeedback;
                subscribed = true;
            }

            feedback = new HoldFeedbackController[course.HoldCount];
            for (int i = 0; i < feedback.Length; i++)
            {
                Transform hold = course.GetHoldTransform(i);
                feedback[i] = hold != null
                    ? hold.GetComponent<HoldFeedbackController>()
                    : null;
            }
        }

        private void OnHoldCompleted(int index)
        {
            if (feedback == null || index < 0 || index >= feedback.Length)
                return;
            if (feedback[index] != null)
                feedback[index].SetState(HoldFeedbackState.Completed);
        }

        private void ResetFeedback()
        {
            if (feedback == null)
                return;

            foreach (HoldFeedbackController visual in feedback)
            {
                if (visual != null)
                    visual.ResetFeedback();
            }
        }

        private void LateUpdate()
        {
            if (course == null)
                return;
            if (feedback == null || feedback.Length != course.HoldCount)
                Bind();
            if (feedback == null)
                return;

            int grabbed = course.GrabbedHoldIndex;

            for (int i = 0; i < feedback.Length; i++)
            {
                HoldFeedbackController visual = feedback[i];
                if (visual == null)
                    continue;

                ClimbingHold hold = course.GetHoldTransform(i)?.GetComponent<ClimbingHold>();
                bool matchesActiveHand = hold == null || hold.AcceptsHand(course.ActiveRequiredHand);
                // Every matching hold is available; no sequence target exists.
                visual.SetHandAvailability(course.IsHoldCompleted(i) || matchesActiveHand);

                if (course.IsHoldCompleted(i))
                {
                    visual.SetState(HoldFeedbackState.Completed, true);
                    continue;
                }
                if (course.IsFinished || !matchesActiveHand)
                {
                    visual.SetState(HoldFeedbackState.Idle);
                    continue;
                }

                if (i == grabbed)
                {
                    visual.SetState(HoldFeedbackState.Holding);
                    continue;
                }

                visual.SetState(HoldFeedbackState.Target);
            }
        }
    }
}
