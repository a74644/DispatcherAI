namespace DispatchAgent.Models;

public class ScenarioFile
{
    public List<ScenarioConfig> Scenarios { get; set; } = new();
}

public class ScenarioConfig
{
    public string Id            { get; set; } = "";
    public string Title         { get; set; } = "";
    public string MenuHint      { get; set; } = "";
    public string WhatToWatch   { get; set; } = "";
    public string ExpectedOutcome { get; set; } = "";
    public string[] Tags        { get; set; } = [];
    public string SiteId        { get; set; } = "";
    public string SiteName      { get; set; } = "";
    public string Location      { get; set; } = "";
    public string ShiftStart    { get; set; } = "";
    public string ShiftEnd      { get; set; } = "";
    public string RequiredRole  { get; set; } = "";
    public int    GuardsRequired { get; set; }
    public string Priority      { get; set; } = "";
}
