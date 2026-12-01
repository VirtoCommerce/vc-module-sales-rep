using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VirtoCommerce.Platform.Core.Common;
using VirtoCommerce.SalesRep.Core.Models.Assistant;
using AssistantConstants = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant;
using Limits = VirtoCommerce.SalesRep.Core.ModuleConstants.Assistant.AnswerLimits;

namespace VirtoCommerce.SalesRep.Data.Assistant;

// Stateless, so it is safe to run after the request that started the call has finished.
public class SalesRepAssistantAnswerValidator
{
    /// <summary>Null, with one of <see cref="AssistantConstants.UnavailableReasons"/>, when the answer cannot be used.</summary>
    public virtual SalesRepAssistantAdvice Validate(SalesRepAssistantAnswerContext context, string answerJson, out string reason, out IList<string> rules)
    {
        ArgumentNullException.ThrowIfNull(context);

        reason = AssistantConstants.UnavailableReasons.InvalidAnswer;
        rules = [];

        var answer = Parse(answerJson);
        if (answer == null || string.IsNullOrWhiteSpace(answer.Summary))
        {
            return null;
        }

        var steps = (answer.Recommendations ?? [])
            .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Title) && !string.IsNullOrWhiteSpace(x.Action))
            .Take(AssistantConstants.MaxRecommendations)
            .ToList();

        var recommendations = new List<SalesRepAssistantRecommendation>();
        var unknownRefs = 0;

        foreach (var step in steps)
        {
            var recommendation = MapStep(context, step, out var hasUnknownRef);
            if (hasUnknownRef)
            {
                unknownRefs++;
            }

            recommendations.Add(recommendation);
            rules = rules.Concat((step.Rules ?? []).Where(x => !string.IsNullOrWhiteSpace(x))).Distinct().ToList();
        }

        // One stray ref is a lapse; every step naming a customer the snapshot never had is an answer about someone else.
        if (unknownRefs > 0 && unknownRefs == recommendations.Count)
        {
            return null;
        }

        var result = AbstractTypeFactory<SalesRepAssistantAdvice>.TryCreateInstance();
        result.Status = AssistantConstants.Statuses.Ok;
        result.Goal = context.Goal;
        result.GeneratedAt = context.GeneratedAt;
        result.ActivitySource = context.ActivitySource;
        result.Summary = Cut(answer.Summary, Limits.Summary);
        result.Recommendations = recommendations;
        result.MissingData = (answer.MissingData ?? [])
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Take(Limits.MissingDataItems)
            .Select(x => Cut(x, Limits.MissingDataItem))
            .ToList();

        reason = null;
        return result;
    }

    protected virtual SalesRepAssistantAnswer Parse(string answerJson)
    {
        if (string.IsNullOrWhiteSpace(answerJson))
        {
            return null;
        }

        try
        {
            return SalesRepAssistantJson.DeserializeAnswer(answerJson);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    protected virtual SalesRepAssistantRecommendation MapStep(SalesRepAssistantAnswerContext context, SalesRepAssistantAnswerStep step, out bool hasUnknownRef)
    {
        hasUnknownRef = false;

        var result = AbstractTypeFactory<SalesRepAssistantRecommendation>.TryCreateInstance();
        result.Title = Cut(step.Title, Limits.Title);
        result.Action = Cut(step.Action, Limits.ActionOrReason);
        result.Reason = Cut(step.Reason, Limits.ActionOrReason) ?? string.Empty;
        result.Confidence = AssistantConstants.Confidence.All.FirstOrDefault(x => x.EqualsIgnoreCase(step.Confidence?.Trim())) ?? AssistantConstants.Confidence.Low;

        if (!string.IsNullOrWhiteSpace(step.CustomerRef))
        {
            if (context.OrganizationIdsByRef.TryGetValue(step.CustomerRef.Trim().ToUpperInvariant(), out var organizationId))
            {
                result.OrganizationId = organizationId;
            }
            else
            {
                hasUnknownRef = true;
            }
        }

        result.OrganizationId ??= context.CustomerOrganizationId;

        result.Evidence = (step.Evidence ?? [])
            .Where(x => x != null && !string.IsNullOrWhiteSpace(x.Value))
            .Select(x => (Source: x, Metric: AssistantConstants.Metrics.All.FirstOrDefault(m => m.EqualsIgnoreCase(x.Metric?.Trim()))))
            .Where(x => x.Metric != null)
            .Take(Limits.EvidencePerStep)
            .Select(x =>
            {
                var evidence = AbstractTypeFactory<SalesRepAssistantEvidence>.TryCreateInstance();
                evidence.Metric = x.Metric;
                evidence.Value = Cut(x.Source.Value, Limits.EvidenceValue);
                evidence.Period = Cut(x.Source.Period, Limits.EvidencePeriod);
                return evidence;
            })
            .ToList();

        return result;
    }

    // Trimmed and cut without splitting a surrogate pair; null for blank text.
    protected static string Cut(string value, int maxLength)
    {
        var text = value?.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        if (text.Length <= maxLength)
        {
            return text;
        }

        var length = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
        return text[..length].TrimEnd();
    }
}
