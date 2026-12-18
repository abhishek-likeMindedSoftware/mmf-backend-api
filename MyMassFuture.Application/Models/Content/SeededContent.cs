namespace MyMassFuture.Application.Models.Content;

/// <summary>How many rows of one kind of system content a seed run added, such as 2 <c>email templates</c>.</summary>
public sealed record SeededContent(string Kind, int Added);
