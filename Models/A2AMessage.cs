namespace DispatchAgent.Models;

public record A2AMessage(
    string FromAgent,    // "DispatcherAI"
    string ToAgent,      // "ReplannerAI"
    string MessageType,  // "PARTIAL_PLAN_RECOVERY_REQUEST"
    string Payload       // JsonSerializer.Serialize(DispatchPlan)
);
