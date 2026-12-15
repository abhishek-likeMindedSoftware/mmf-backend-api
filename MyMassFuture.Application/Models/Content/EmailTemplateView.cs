namespace MyMassFuture.Application.Models.Content;

/// <summary>The text of a Published email template, with <c>{{merge_fields}}</c> still in it.</summary>
public sealed record EmailTemplateView(string Subject, string BodyHtml);
