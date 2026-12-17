using static DesktopCar.Core.SimulationMath;

namespace DesktopCar.Core;

internal sealed class ActionScheduler
{
    internal const int MaxQueuedActions = 16;
    private readonly SimulationContext c;
    private readonly Queue<PetAction> queue = new();
    internal ActionScheduler(SimulationContext context) { c = context; }
    internal int QueuedCount => queue.Count;
    internal PetAction CurrentAction { get; private set; }

    internal void DiscardPending() => queue.Clear();
    internal void QueuePending(PetAction action)
    {
        if (!CanStart(action)) return;
        if (queue.Count >= MaxQueuedActions)
        {
            c.Presentation.TraceCursorBehavior("action queue full");
            return;
        }
        queue.Enqueue(action);
    }

    private bool CanStart(PetAction action) => action != null && c.Coordinator.CanAcceptAction(action.Origin);

    internal void EnqueueAction(PetAction action)
    {
        if (!CanStart(action)) return;
        if (action.Origin == ActionOrigin.User && CurrentAction?.Origin == ActionOrigin.Autonomous)
            ClearActionQueue("user command preempted autonomous sequence");
        if (queue.Count >= MaxQueuedActions)
        {
            c.Presentation.TraceCursorBehavior("action queue full");
            return;
        }
        queue.Enqueue(action);
        if (CurrentAction == null) StartNextAction();
    }

    internal void ReplaceActionQueue(PetAction action)
    {
        if (!CanStart(action)) return;
        if (CurrentAction != null) c.Presentation.TraceCursorBehavior("manual override");
        else if (c.Coordinator.State == PetState.ObservingCursor)
            c.Presentation.TraceCursorBehavior("manual override during observing");
        else if (c.Coordinator.State == PetState.Bored)
            c.Presentation.TraceCursorBehavior("manual override during bored");
        c.Behavior.MarkMeaningfulInteraction();
        ClearActionQueue("manual override");
        EnqueueAction(action);
    }

    private PetAction EndCurrentAction(string reason)
    {
        var action = CurrentAction;
        // Detach before End: recursive cancellation cannot invoke End twice.
        CurrentAction = null;
        if (action == null) { c.Coordinator.ClearActionTarget(); return null; }
        try { action.End(new ActionContext(c, action.Origin)); }
        finally
        {
            c.Coordinator.ActionEnded(action);
            c.Presentation.TraceCursorBehavior($"action ended name={action.Name} origin={action.Origin} reason={reason}");
        }
        return action;
    }

    internal void ClearActionQueue(string reason = "queue cleared")
    {
        queue.Clear();
        EndCurrentAction(reason);
    }

    internal void UpdateActionQueue()
    {
        if (c.Coordinator.ChargeCycleActive) return;
        if (c.Coordinator.State == PetState.Bored
            && Distance(c.Motion.GetCarCenterOnScreen(), c.Input.CursorPosition) <= SimulationTuning.BoredExitOnInteractionThreshold)
        {
            c.Presentation.TraceCursorBehavior("exit bored on interaction");
            c.Behavior.MarkMeaningfulInteraction();
            ClearActionQueue("interaction ended boredom");
            c.Coordinator.BeginIdle(reason: "interaction ended boredom");
            return;
        }
        if (CurrentAction == null) StartNextAction();
        var action = CurrentAction;
        if (action == null) return;
        var context = new ActionContext(c, action.Origin);
        action.Update(context, c.Now);
        if (CurrentAction == action && action.IsComplete(context, c.Now)) CompleteCurrentAction();
    }

    internal void StartNextAction()
    {
        if (CurrentAction != null || queue.Count == 0) return;
        if (!CanStart(queue.Peek())) { queue.Clear(); return; }
        CurrentAction = queue.Dequeue();
        CurrentAction.Begin(new ActionContext(c, CurrentAction.Origin));
    }

    internal void CompleteCurrentAction()
    {
        if (CurrentAction == null) return;
        var completed = EndCurrentAction("completed");
        if (queue.Count > 0) { StartNextAction(); return; }
        if (completed is ClickFleeAction) c.Coordinator.FinishClickFlee();
        else c.Coordinator.BeginIdle(reason: $"action completed:{completed.Name}");
    }
}
