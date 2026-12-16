#nullable enable

using Godot;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

public partial class MissionEditor : Control
{
    private enum Section { Mission, Sites, Routes, Jobs, Objectives, Challenges }
    private enum Tool { Land, Water, Site, Route, Crossing }

    public string? DraftId { get; set; }

    private MissionDraftStore _store = null!;
    private MissionDraft? _draft;
    private readonly int[] _selectedRows = new int[6];
    private readonly List<(MissionPack Pack, PackMission Mission)> _sources = [];
    private string[] _draftIds = [];
    private MenuPage _page = null!;
    private OptionButton _source = null!;
    private OptionButton _draftList = null!;
    private Button _openSource = null!;
    private Button _newTemplate = null!;
    private Button _reopen = null!;
    private OptionButton _sections = null!;
    private OptionButton _tools = null!;
    private HFlowContainer _library = null!;
    private Button _libraryToggle = null!;
    private VBoxContainer _workbench = null!;
    private MissionEditorMap _map = null!;
    private ScrollContainer _fieldsScroll = null!;
    private VBoxContainer _fields = null!;
    private PanelContainer _inspectorNotice = null!;
    private Label _fieldError = null!;
    private Label _draftTitle = null!;
    private Label _draftState = null!;
    private Label _toolHelp = null!;
    private PackMission Mission => _draft!.Mission;
    private Section CurrentSection => (Section)_sections.Selected;

    public override void _Ready()
    {
        _store = GodotMissionPacks.DraftStore();
        _page = MenuPage.Mount(this, "Mission Editor", () => Run(() =>
        {
            SaveCurrent();
            GetTree().ChangeSceneToFile(GodotMissionPacks.BriefingPath);
        }));

        BuildLibrary();
        BuildWorkbench();

        Run(() =>
        {
            RefreshSources();
            RefreshDrafts();
            if (DraftId is { } id)
            {
                OpenDraft(_store.Load(id), saved: true);
                Message("Returned to the saved draft.");
            }
        });
        if (_draft is null)
            (_source.Disabled ? _page.Back : _source).GrabFocus();
    }

    private void BuildLibrary()
    {
        _library = new HFlowContainer();
        _page.Body.AddChild(_library);
        var published = MenuPage.AddCard(_library, minimumWidth: 302);
        MenuPage.AddText(published, "Published missions", "SectionTitle");
        _source = MissionEditorForm.AddOptions(published, []);
        var sourceActions = new HFlowContainer();
        published.AddChild(sourceActions);
        _openSource = AddButton(sourceActions, "Open as Draft", () => OpenSource(false), primary: true);
        _newTemplate = AddButton(sourceActions, "New from Template", () => OpenSource(true));

        var drafts = MenuPage.AddCard(_library, minimumWidth: 258);
        MenuPage.AddText(drafts, "Saved drafts", "SectionTitle");
        _draftList = MissionEditorForm.AddOptions(drafts, []);
        var draftActions = new HFlowContainer();
        drafts.AddChild(draftActions);
        _reopen = AddButton(draftActions, "Reopen Draft", () => Run(() =>
        {
            if (_draftList.Selected < 0 || _draftList.Selected >= _draftIds.Length)
                return;

            string id = _draftIds[_draftList.Selected];
            SaveCurrent();
            OpenDraft(_store.Load(id), saved: true);
        }));
    }

    private void BuildWorkbench()
    {
        _workbench = new VBoxContainer { Visible = false };
        _page.Body.AddChild(_workbench);
        var draft = MenuPage.AddCard(_workbench);
        var draftHeader = new HFlowContainer();
        draft.AddChild(draftHeader);
        _draftTitle = MenuPage.AddText(draftHeader, "", "Prompt");
        _draftTitle.CustomMinimumSize = new Vector2(185, 0);
        _libraryToggle = AddButton(draftHeader, "Draft library", () => SetLibraryVisible(!_library.Visible));
        _draftState = MenuPage.AddText(draft, "", "Muted");

        var actions = new HFlowContainer();
        draft.AddChild(actions);
        AddButton(actions, "Save Draft", () => Run(() => { SaveCurrent(); Message("Draft saved locally."); }), primary: true);
        AddButton(actions, "Validate", () => Run(() =>
        {
            MissionDraftStore.Validate(_draft!.Pack, GodotMissionPacks.AssetExists);
            Message("Draft passes validation.");
        }));
        AddButton(actions, "Test Play", () => Run(() =>
        {
            var draft = _draft! with { InspectorTab = _sections.Selected };
            var test = _store.CreatePlaytest(draft, GodotMissionPacks.AssetExists);
            GodotMissionPacks.OpenMission(GetTree(), test.Pack, MissionPackLoader.GetMission(test.Pack, test.MissionId),
                launch: new MissionLaunch(test.DatabasePath, draft.Id));
        }));
        AddButton(actions, "Export Pack", () => Run(() =>
        {
            SaveCurrent();
            var pack = _store.Publish(_draft!, GodotMissionPacks.BundledVersions(_draft!.Pack.Id), GodotMissionPacks.AssetExists);
            RefreshSources();
            Message($"Exported {pack.Id} v{pack.Version} to user://Content/{pack.Id}/{pack.Version}.json. Open it from Local Packs.");
        }));

        var split = new HFlowContainer();
        _workbench.AddChild(split);
        BuildMap(split);
        BuildInspector(split);
    }

    private void BuildMap(Container split)
    {
        var mapPanel = MenuPage.AddCard(split, minimumWidth: 334);
        mapPanel.GetParent<PanelContainer>().SizeFlagsStretchRatio = 1.35f;
        var toolbar = new HFlowContainer();
        mapPanel.AddChild(toolbar);
        MenuPage.AddText(toolbar, "Mission map", "SectionTitle");
        _tools = MissionEditorForm.AddOptions(toolbar, ["Paint Land", "Paint Water", "Place or Move Site", "Draw Route", "Set Crossing Cell"]);
        _tools.CustomMinimumSize = new Vector2(208, 42);
        _tools.SizeFlagsHorizontal = SizeFlags.ShrinkBegin;
        _tools.ItemSelected += index => SetTool((Tool)index);
        _toolHelp = MenuPage.AddText(mapPanel, "", "Muted");

        var frame = MenuPage.AddCard(mapPanel, "MetricCard");
        var mapScroll = new ScrollContainer { CustomMinimumSize = new Vector2(0, 370) };
        frame.AddChild(mapScroll);
        var center = new CenterContainer
        {
            SizeFlagsHorizontal = SizeFlags.ExpandFill,
            SizeFlagsVertical = SizeFlags.ExpandFill
        };
        mapScroll.AddChild(center);
        _map = new MissionEditorMap { PaintOnDrag = true };
        center.AddChild(_map);
        mapScroll.Resized += () => _map.FitGrid(mapScroll.Size);
        _map.CellClicked += cell => Run(() => ApplyMapTool(cell));
        _map.CursorMoved += cell =>
        {
            Vector2 offset = _map.GetGlobalRect().Position - mapScroll.GetGlobalRect().Position + cell.Position;
            var visibleSize = mapScroll.Size;
            if (mapScroll.GetVScrollBar().Visible)
                visibleSize.X -= mapScroll.GetVScrollBar().Size.X;
            if (mapScroll.GetHScrollBar().Visible)
                visibleSize.Y -= mapScroll.GetHScrollBar().Size.Y;
            var delta = offset.Min(Vector2.Zero) + (offset + cell.Size - visibleSize).Max(Vector2.Zero);
            if (delta.X != 0)
                mapScroll.ScrollHorizontal += Mathf.RoundToInt(delta.X);
            if (delta.Y != 0)
                mapScroll.ScrollVertical += Mathf.RoundToInt(delta.Y);
        };
        MenuPage.AddText(mapPanel, "Arrow keys move the cursor. Enter applies the tool.", "Muted");
    }

    private void BuildInspector(Container split)
    {
        var inspector = MenuPage.AddCard(split, minimumWidth: 308);
        MenuPage.AddText(inspector, "Inspector", "SectionTitle");
        _sections = MissionEditorForm.AddOptions(inspector, ["Mission", "Sites", "Routes", "Jobs", "Objectives", "Challenges"]);
        _sections.ItemSelected += index => SelectSection((Section)index);

        var notice = MenuPage.AddCard(inspector, "FeedbackCard");
        _inspectorNotice = notice.GetParent<PanelContainer>();
        _inspectorNotice.Hide();
        _fieldError = MenuPage.AddText(notice, "", "FeedbackText");

        _fieldsScroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(0, 400), SizeFlagsVertical = SizeFlags.ExpandFill,
            FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled
        };
        inspector.AddChild(_fieldsScroll);
        _fields = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _fields.AddThemeConstantOverride("separation", 13);
        _fieldsScroll.AddChild(_fields);
    }

    private void SetLibraryVisible(bool visible)
    {
        _library.Visible = visible;
        _libraryToggle.Text = visible ? "Hide draft library" : "Draft library";
        if (visible)
            _source.GrabFocus();
    }

    private void RefreshSources()
    {
        _sources.Clear();
        _source.Clear();
        foreach (var reference in GodotMissionPacks.LoadCatalog())
        {
            _sources.Add(GodotMissionPacks.LoadMission(reference));
        }
        _sources.AddRange(GodotMissionPacks.LoadLocalPacks()
            .SelectMany(pack => pack.Missions.Select(mission => (pack, mission))));
        foreach (var (pack, mission) in _sources)
        {
            _source.AddItem($"{mission.Title} · {pack.Id} v{pack.Version}");
        }
        bool available = _sources.Count > 0;
        if (!available)
            _source.AddItem("No published missions available");
        _source.Select(0);
        _source.Disabled = _openSource.Disabled = _newTemplate.Disabled = !available;
    }

    private void RefreshDrafts()
    {
        _draftIds = _store.ListDraftIds();
        _draftList.Clear();
        foreach (string id in _draftIds)
        {
            try
            {
                var draft = _store.Load(id);
                _draftList.AddItem($"{draft.Mission.Title} · {id[..8]}");
            }
            catch (Exception error) when (error is IOException or InvalidDataException)
            {
                _draftList.AddItem($"Unavailable draft · {id[..8]}");
            }
        }
        int active = Array.IndexOf(_draftIds, _draft?.Id);
        bool available = _draftIds.Length > 0;
        if (!available)
            _draftList.AddItem("No saved drafts yet");
        _draftList.Select(Math.Max(0, active));
        _draftList.Disabled = _reopen.Disabled = !available;
    }

    private void OpenSource(bool newPack) => Run(() =>
    {
        if (_source.Selected < 0 || _source.Selected >= _sources.Count)
        {
            return;
        }
        SaveCurrent();
        var (pack, mission) = _sources[_source.Selected];
        OpenDraft(_store.FromPublished(pack, mission, newPack), saved: false);
    });

    private void OpenDraft(MissionDraft draft, bool saved)
    {
        _draft = draft;
        Array.Clear(_selectedRows);
        _workbench.Show();
        SetLibraryVisible(false);
        _draftState.Text = saved ? "Saved locally" : "Unsaved draft";
        _tools.Select((int)Tool.Land);
        SetTool(Tool.Land);
        Message("");
        SelectSection((Section)Math.Clamp(draft.InspectorTab, 0, _sections.ItemCount - 1));
        _libraryToggle.GrabFocus();
    }

    private void SaveCurrent()
    {
        if (_draft is not null)
        {
            _draft = _draft with { InspectorTab = _sections.Selected };
            _store.Save(_draft);
            _draftState.Text = "Saved locally";
            RefreshDrafts();
        }
    }

    private void SetTool(Tool tool)
    {
        _map.PaintOnDrag = tool is Tool.Land or Tool.Water;
        _toolHelp.Text = tool switch
        {
            Tool.Site => "Select a site, then click a free cell to move it.",
            Tool.Route => "Click the origin, then each adjacent cell to the destination.",
            Tool.Crossing => "Select a route, then click an interior cell on its path.",
            _ => "Click or drag across the grid to paint terrain."
        };
        if (tool == Tool.Site)
            SelectSection(Section.Sites);
        else if (tool is Tool.Route or Tool.Crossing)
            SelectSection(Section.Routes);
    }

    private void ApplyMapTool(ClinicCell cell)
    {
        if (_draft is null)
        {
            return;
        }
        var tool = (Tool)_tools.Selected;
        if (tool is Tool.Land or Tool.Water)
        {
            var rows = (string[])Mission.Tiles.Clone();
            var row = rows[cell.Y].ToCharArray();
            var tile = tool == Tool.Land ? '.' : '~';
            if (row[cell.X] != tile)
            {
                row[cell.X] = tile;
                rows[cell.Y] = new string(row);
                EditMission(mission => mission with { Tiles = rows });
            }
            return;
        }
        if (tool == Tool.Site)
        {
            int selected = Math.Min(_selectedRows[(int)Section.Sites], Mission.Sites.Length - 1);
            if (selected < 0)
            {
                AddSite(cell);
                return;
            }
            int occupied = Array.FindIndex(Mission.Sites, site => site.Position == cell);
            if (occupied >= 0)
            {
                _selectedRows[(int)Section.Sites] = occupied;
                RefreshInspector();
                UpdateMap();
                return;
            }
            EditMission(mission => mission with { Sites = Change(mission.Sites, selected, site => site with { Position = cell }) });
            RefreshInspector();
            Message("Site moved. Reconnect affected routes if their endpoints changed.");
            return;
        }

        int routeIndex = Math.Min(_selectedRows[(int)Section.Routes], Mission.Routes.Length - 1);
        if (routeIndex < 0)
        {
            Message("Add a route in the inspector first.");
            return;
        }
        var route = Mission.Routes[routeIndex];
        if (tool == Tool.Crossing)
        {
            int index = Array.IndexOf(route.Cells, cell);
            if (index <= 0 || index >= route.Cells.Length - 1)
            {
                Message("Choose a cell between the route endpoints.");
                return;
            }
            EditMission(mission => mission with { Routes = Change(mission.Routes, routeIndex, item => item with { CrossingCell = cell }) });
            RefreshInspector();
            return;
        }

        var origin = Mission.Sites.FirstOrDefault(site => site.Id == route.From);
        var destination = Mission.Sites.FirstOrDefault(site => site.Id == route.To);
        if (origin is null || destination is null || origin.Id == destination.Id)
        {
            Message("Choose two different route endpoints before drawing.");
            return;
        }
        if (cell == origin.Position)
        {
            EditMission(mission => mission with { Routes = Change(mission.Routes, routeIndex, item => item with { Cells = [cell] }) });
            return;
        }
        if (route.Cells.Length == 0 || route.Cells[0] != origin.Position || route.Cells[^1] == destination.Position ||
            Math.Abs(route.Cells[^1].X - cell.X) + Math.Abs(route.Cells[^1].Y - cell.Y) != 1 ||
            route.Cells.Contains(cell))
        {
            Message("Start from the origin or add one adjacent cell to the current path.");
            return;
        }
        var cells = route.Cells.Append(cell).ToArray();
        int crossingIndex = Array.IndexOf(cells, route.CrossingCell);
        bool needsCrossing = cell == destination.Position && cells.Length >= 3 &&
            (crossingIndex <= 0 || crossingIndex == cells.Length - 1);
        EditMission(mission => mission with
        {
            Routes = Change(mission.Routes, routeIndex, item => item with
            {
                Cells = cells,
                CrossingCell = needsCrossing ? cells[cells.Length / 2] : item.CrossingCell
            })
        });
        if (cell == destination.Position)
        {
            RefreshInspector();
            Message("Route connected. Validate to check its capacity and crossing.");
        }
    }

    private void SelectSection(Section section)
    {
        _sections.Select((int)section);
        RefreshInspector();
        _fieldsScroll.ScrollVertical = 0;
        UpdateMap();
    }

    private void EditMission(Func<PackMission, PackMission> update)
    {
        var draft = _draft!;
        var index = Array.FindIndex(draft.Pack.Missions, mission => mission.Id == draft.MissionId);
        _draft = draft with { Pack = draft.Pack with { Missions = Change(draft.Pack.Missions, index, update) } };
        Changed();
    }

    private void Changed()
    {
        UpdateMap();
        _draftState.Text = "Unsaved changes";
        Message("");
    }

    private void UpdateMap()
    {
        if (_draft is not null)
        {
            _draftTitle.Text = string.IsNullOrWhiteSpace(Mission.Title) ? "Untitled mission" : Mission.Title;
            _map.SetMission(Mission, CurrentSection == Section.Sites ? _selectedRows[(int)Section.Sites] : -1,
                CurrentSection == Section.Routes ? _selectedRows[(int)Section.Routes] : -1);
        }
    }

    private void RefreshInspector()
    {
        foreach (var child in _fields.GetChildren())
        {
            _fields.RemoveChild(child);
            child.QueueFree();
        }
        if (_draft is null)
        {
            return;
        }
        var form = new MissionEditorForm(_fields);
        switch (CurrentSection)
        {
            case Section.Mission: ShowMission(form); break;
            case Section.Sites: ShowSites(form); break;
            case Section.Routes: ShowRoutes(form); break;
            case Section.Jobs: ShowJobs(form); break;
            case Section.Objectives: ShowObjectives(form); break;
            case Section.Challenges: ShowChallenges(form); break;
        }
    }

    private void ShowMission(MissionEditorForm form)
    {
        var mission = Mission;
        form.Text("Title", mission.Title, title => EditMission(item => item with { Title = title }));
        form.Multiline("Briefing", mission.Briefing, text => EditMission(item => item with { Briefing = text }));
        form.Number("Grid width", mission.Width, width => Resize(width, Mission.Height), 1, Math.Max(48, mission.Width));
        form.Number("Grid height", mission.Height, height => Resize(Mission.Width, height), 1, Math.Max(48, mission.Height));
        if (mission.Power is { } power)
        {
            form.Fraction("Fuel (L)", power.Fuel, fuel => EditMission(item => item with { Power = item.Power! with { Fuel = fuel } }), false);
        }
        else if (mission.Supplies is { } supplies)
        {
            form.Number("Water stock", supplies.Water, value => EditMission(item => item with { Supplies = item.Supplies! with { Water = value } }));
            form.Number("Blanket stock", supplies.Blankets, value => EditMission(item => item with { Supplies = item.Supplies! with { Blankets = value } }));
        }
        else if (mission.InitialStock is { } stock)
        {
            form.Fraction("Timber (m)", stock.Timber, timber => EditMission(item => item with { InitialStock = item.InitialStock! with { Timber = timber } }), false);
            form.Number("Depot crates", stock.DepotCrates, value => EditMission(item => item with { InitialStock = item.InitialStock! with { DepotCrates = value } }));
            form.Number("Clinic crates", stock.ClinicCrates, value => EditMission(item => item with { InitialStock = item.InitialStock! with { ClinicCrates = value } }));
        }
    }

    private void Resize(int width, int height) => EditMission(item => item with
    {
        Width = width,
        Height = height,
        Tiles = Enumerable.Range(0, height).Select(y => y < item.Tiles.Length
            ? item.Tiles[y][..Math.Min(width, item.Tiles[y].Length)].PadRight(width, '.')
            : new string('.', width)).ToArray()
    });

    private void ShowSites(MissionEditorForm form)
    {
        var sites = Mission.Sites;
        int index = SelectRow(form, sites.Select(site => site.Id).ToArray(), "Site", () => AddSite(),
            i => EditMission(item => item with { Sites = Remove(item.Sites, i) }));
        if (index < 0)
        {
            return;
        }
        var site = sites[index];
        void Edit(Func<PackSite, PackSite> change) => EditMission(item => item with { Sites = Change(item.Sites, index, change) });
        form.Text("Site ID", site.Id, id => Edit(item => item with { Id = id }));
        form.Number("Cell X", site.Position.X, x => Edit(item => item with { Position = item.Position with { X = x } }));
        form.Number("Cell Y", site.Position.Y, y => Edit(item => item with { Position = item.Position with { Y = y } }));
    }

    private void AddSite(ClinicCell? selected = null)
    {
        var free = selected ?? Enumerable.Range(0, Mission.Width * Mission.Height)
            .Select(i => new ClinicCell(i % Mission.Width, i / Mission.Width))
            .FirstOrDefault(cell => Mission.Sites.All(site => site.Position != cell), new ClinicCell(-1, -1));
        if (free.X < 0)
        {
            Message("Enlarge the grid to add another site.");
            return;
        }
        string id = NextId("site", Mission.Sites.Select(site => site.Id));
        EditMission(item => item with { Sites = [.. item.Sites, new PackSite(id, free)] });
        _selectedRows[(int)Section.Sites] = Mission.Sites.Length - 1;
        RefreshInspector();
        UpdateMap();
    }

    private void ShowRoutes(MissionEditorForm form)
    {
        var routes = Mission.Routes;
        int index = SelectRow(form, routes.Select(route => route.Id).ToArray(), "Route", () =>
        {
            string id = NextId("route", Mission.Routes.Select(route => route.Id));
            var source = Mission.Sites.FirstOrDefault(site => site.Id == "depot")?.Id ?? "";
            var target = Mission.Sites.FirstOrDefault(site => site.Id != source)?.Id ?? "";
            EditMission(item => item with { Routes = [.. item.Routes, new PackRoute(id, "New route", source, target, 1, "open", default, [])] });
        }, i => EditMission(item => item with { Routes = Remove(item.Routes, i) }));
        if (index < 0)
        {
            return;
        }
        var route = routes[index];
        void Edit(Func<PackRoute, PackRoute> change) => EditMission(item => item with { Routes = Change(item.Routes, index, change) });
        form.Text("Route ID", route.Id, id => Edit(item => item with { Id = id }));
        form.Text("Name", route.Name, name => Edit(item => item with { Name = name }));
        Reference(form, "Origin site", Mission.Sites.Select(site => site.Id), route.From, id => Edit(item => item with { From = id }));
        Reference(form, "Destination site", Mission.Sites.Select(site => site.Id), route.To, id => Edit(item => item with { To = id }));
        form.Number("Capacity per trip", route.Capacity, capacity => Edit(item => item with { Capacity = capacity }));
        form.Choice("Initial status", ["open", "blocked"], route.InitialStatus == "blocked" ? 1 : 0,
            selected => Edit(item => item with { InitialStatus = selected == 0 ? "open" : "blocked" }));
        form.Number("Crossing X", route.CrossingCell.X, x => Edit(item => item with { CrossingCell = item.CrossingCell with { X = x } }));
        form.Number("Crossing Y", route.CrossingCell.Y, y => Edit(item => item with { CrossingCell = item.CrossingCell with { Y = y } }));
        form.Button("Draw on Map", () => UseMapTool(Tool.Route));
        form.Button("Set Crossing on Map", () => UseMapTool(Tool.Crossing));
        form.Button("Undo Last Route Cell", () =>
        {
            Edit(item => item with { Cells = item.Cells.Length > 0 ? item.Cells[..^1] : [] });
            RefreshInspector();
        });
        form.Button("Clear Route Path", () =>
        {
            Edit(item => item with { Cells = [] });
            RefreshInspector();
        });
    }

    private void ShowJobs(MissionEditorForm form)
    {
        if (Mission.Power is not null)
        {
            ShowPower(form, objectives: false);
            return;
        }
        if (Mission.Supplies is not null)
        {
            ShowSupplies(form, objectives: false);
            return;
        }

        int index = SelectRow(form, Mission.Jobs.Select(job => job.Id).ToArray(), "Repair job", () =>
        {
            string id = NextId("repair", Mission.Jobs.Select(job => job.Id));
            string route = Mission.Routes.FirstOrDefault(route => Mission.Jobs.All(job => job.RouteId != route.Id))?.Id ?? "";
            EditMission(item => item with { Jobs = [.. item.Jobs, new PackRepairJob(id, route, new PackFraction(0, 1, "m"), "", [])] });
        }, i => EditMission(item => item with { Jobs = Remove(item.Jobs, i) }));
        if (index < 0)
        {
            return;
        }
        var job = Mission.Jobs[index];
        void Edit(Func<PackRepairJob, PackRepairJob> change) => EditMission(item => item with { Jobs = Change(item.Jobs, index, change) });
        form.Text("Job ID", job.Id, id => Edit(item => item with { Id = id }));
        Reference(form, "Target route", Mission.Routes.Select(route => route.Id), job.RouteId, id => Edit(item => item with { RouteId = id }));
        form.Text("Prerequisite job IDs (comma-separated)", string.Join(", ", job.PrerequisiteIds),
            text => Edit(item => item with { PrerequisiteIds = SplitIds(text) }));
        form.Fraction("Repair cost (m)", job.RepairCost, value => Edit(item => item with { RepairCost = value }), false);
        ChallengeReference(form, "Challenge", job.ChallengeId, id => Edit(item => item with { ChallengeId = id }));
        form.Label("Effect · Open the target route.");
    }

    private void ShowObjectives(MissionEditorForm form)
    {
        if (Mission.Power is not null)
        {
            ShowPower(form, objectives: true);
            return;
        }
        if (Mission.Supplies is not null)
        {
            ShowSupplies(form, objectives: true);
            return;
        }

        int index = SelectRow(form, Mission.Objectives.Select(objective => objective.Id).ToArray(), "Delivery objective", () =>
        {
            string id = NextId("goal", Mission.Objectives.Select(objective => objective.Id));
            EditMission(item => item with { Objectives = [.. item.Objectives, new PackObjective(id, false, "deliver_crates", "clinic", 1, [])] });
        }, i => EditMission(item => item with { Objectives = Remove(item.Objectives, i) }));
        if (index < 0)
        {
            return;
        }
        var goal = Mission.Objectives[index];
        void Edit(Func<PackObjective, PackObjective> change) =>
            EditMission(item => item with { Objectives = Change(item.Objectives, index, change) });
        form.Text("Objective ID", goal.Id, id => Edit(item => item with { Id = id }));
        form.Flag("Required for completion", goal.Required, required => Edit(item => item with { Required = required }));
        Reference(form, "Delivery site", Mission.Sites.Select(site => site.Id), goal.SiteId, site => Edit(item => item with { SiteId = site }));
        form.Number("Crates required", goal.Crates, crates => Edit(item => item with { Crates = crates }));
        form.Text("Prerequisite objective IDs (comma-separated)", string.Join(", ", goal.PrerequisiteIds),
            text => Edit(item => item with { PrerequisiteIds = SplitIds(text) }));
    }

    private void ShowPower(MissionEditorForm form, bool objectives)
    {
        var sites = Mission.Power!.Sites;
        int index = SelectRow(form, sites.Select(site => site.SiteId).ToArray(), "Power site", objectives ? null : () =>
        {
            string id = Mission.Sites.FirstOrDefault(site => site.Id != "depot" && sites.All(power => power.SiteId != site.Id))?.Id ?? "";
            EditMission(item => item with
            {
                Power = item.Power! with { Sites = [.. item.Power.Sites, new PackPowerSite(id, "New power site", "P", new(1, 2, "L/h"), 1, 1, "")] }
            });
        }, objectives ? null : i => EditMission(item => item with { Power = item.Power! with { Sites = Remove(item.Power.Sites, i) } }));
        if (index < 0)
        {
            return;
        }
        var site = sites[index];
        void Edit(Func<PackPowerSite, PackPowerSite> change) =>
            EditMission(item => item with { Power = item.Power! with { Sites = Change(item.Power.Sites, index, change) } });
        if (objectives)
        {
            form.Label("Required · Power this site for the configured runtime.");
            form.Number("Required runtime (hours)", site.RequiredHours, hours => Edit(item => item with { RequiredHours = hours }));
            return;
        }
        Reference(form, "Target site", Mission.Sites.Where(site => site.Id != "depot").Select(site => site.Id),
            site.SiteId, id => Edit(item => item with { SiteId = id }));
        form.Text("Power site name", site.Name, name => Edit(item => item with { Name = name }));
        form.Text("Map marker", site.Marker, marker => Edit(item => item with { Marker = marker }));
        form.Fraction("Consumption rate (L/h)", site.Rate, rate => Edit(item => item with { Rate = rate }), false);
        form.Number("Maximum runtime (hours)", site.MaxHours, hours => Edit(item => item with { MaxHours = hours }));
        ChallengeReference(form, "Challenge", site.ChallengeId, id => Edit(item => item with { ChallengeId = id }));
        form.Label("Effect · The shared depot pays rate × hours to power the target.");
    }

    private void ShowSupplies(MissionEditorForm form, bool objectives)
    {
        var supply = Mission.Supplies!;
        int index = SelectRow(form, supply.Shelters.Select(shelter => shelter.SiteId).ToArray(), "Shelter", objectives ? null : () =>
        {
            string id = Mission.Sites.FirstOrDefault(site => site.Id != "depot" && supply.Shelters.All(target => target.SiteId != site.Id))?.Id ?? "";
            EditMission(item => item with
            {
                Supplies = item.Supplies! with { Shelters = [.. item.Supplies.Shelters, new PackShelter(id, "New shelter", "S", 1, 1, 1, "")] }
            });
        }, objectives ? null : i => EditMission(item => item with
        {
            Supplies = item.Supplies! with { Shelters = Remove(item.Supplies.Shelters, i) }
        }));
        if (index >= 0)
        {
            var shelter = supply.Shelters[index];
            void Edit(Func<PackShelter, PackShelter> change) => EditMission(item => item with
            {
                Supplies = item.Supplies! with { Shelters = Change(item.Supplies.Shelters, index, change) }
            });
            if (objectives)
            {
                form.Number("Required kits", shelter.RequiredKits, count => Edit(item => item with { RequiredKits = count }));
            }
            else
            {
                Reference(form, "Target shelter", Mission.Sites.Where(site => site.Id != "depot").Select(site => site.Id),
                    shelter.SiteId, id => Edit(item => item with { SiteId = id }));
                form.Text("Shelter name", shelter.Name, name => Edit(item => item with { Name = name }));
                form.Text("Map marker", shelter.Marker, marker => Edit(item => item with { Marker = marker }));
                form.Number("Water per kit", shelter.WaterPerKit, water => Edit(item => item with { WaterPerKit = water }));
                form.Number("Blankets per kit", shelter.BlanketsPerKit, blankets => Edit(item => item with { BlanketsPerKit = blankets }));
                ChallengeReference(form, "Assembly challenge", shelter.ChallengeId, id => Edit(item => item with { ChallengeId = id }));
                form.Label("Effect · Assemble kits for this shelter using the depot stock.");
            }
        }

        if (objectives)
        {
            Reference(form, "Optional one-trip route", Mission.Routes.Select(route => route.Id), supply.BonusRouteId,
                id => EditMission(item => item with { Supplies = item.Supplies! with { BonusRouteId = id } }));
        }
        else
        {
            ChallengeReference(form, "First delivery challenge", supply.RouteChallengeId,
                id => EditMission(item => item with { Supplies = item.Supplies! with { RouteChallengeId = id } }));
        }
    }

    private void ShowChallenges(MissionEditorForm form)
    {
        var draft = _draft!;
        int index = SelectRow(form, draft.Pack.Challenges.Select(challenge => challenge.Id).ToArray(), "Challenge", () =>
        {
            var pack = _draft!.Pack;
            string id = NextId("question", pack.Challenges.Select(challenge => challenge.Id));
            var challenge = new PackChallenge(id, pack.Skills.First().Id, "Enter the question.",
                new PackAnswer(PackAnswer.ExactFraction, null, new PackFraction(1, 1, "m"), []),
                "Try again.", "Correct.");
            _draft = _draft with { Pack = pack with { Challenges = [.. pack.Challenges, challenge] } };
            Changed();
        }, i =>
        {
            _draft = _draft! with { Pack = _draft!.Pack with { Challenges = Remove(_draft.Pack.Challenges, i) } };
            Changed();
        });
        if (index < 0)
        {
            return;
        }

        var challenge = _draft!.Pack.Challenges[index];
        void Edit(Func<PackChallenge, PackChallenge> change)
        {
            _draft = _draft! with { Pack = _draft!.Pack with { Challenges = Change(_draft.Pack.Challenges, index, change) } };
            Changed();
        }
        void EditAnswer(Func<PackAnswer, PackAnswer> change) => Edit(item => item with { Answer = change(item.Answer) });
        form.Text("Challenge ID", challenge.Id, id => Edit(item => item with { Id = id }));
        Reference(form, "Skill", _draft.Pack.Skills.Select(skill => skill.Id), challenge.SkillId, id => Edit(item => item with { SkillId = id }));
        form.Multiline("Prompt", challenge.Prompt, text => Edit(item => item with { Prompt = text }));
        form.Choice("Answer type", ["Exact fraction", "Multiple choice"], challenge.Answer.Type == PackAnswer.ExactFraction ? 0 : 1, type =>
        {
            EditAnswer(answer => type == 0
                ? answer with { Type = PackAnswer.ExactFraction, CorrectOptionId = null, Options = [] }
                : answer with
                {
                    Type = PackAnswer.MultipleChoice, CorrectOptionId = "a",
                    Options = [new("a", answer.Expected), new("b", answer.Expected with
                    {
                        Numerator = answer.Expected.Numerator > 0 ? answer.Expected.Numerator - 1 : 1
                    })]
                });
            RefreshInspector();
        });
        form.Fraction("Expected answer", challenge.Answer.Expected, value => EditAnswer(answer => answer with { Expected = value }));
        if (challenge.Answer.Type == PackAnswer.MultipleChoice)
        {
            form.Text("Correct option ID", challenge.Answer.CorrectOptionId ?? "",
                id => EditAnswer(answer => answer with { CorrectOptionId = Optional(id) }));
            for (int i = 0; i < challenge.Answer.Options.Length; i++)
            {
                int optionIndex = i;
                var option = challenge.Answer.Options[i];
                void EditOption(Func<PackOption, PackOption> change) =>
                    EditAnswer(answer => answer with { Options = Change(answer.Options, optionIndex, change) });
                form.Text($"Option {i + 1} ID", option.Id, id => EditOption(item => item with { Id = id }));
                form.Fraction($"Option {i + 1} value", option.Value, value => EditOption(item => item with { Value = value }));
                form.Text($"Option {i + 1} feedback", option.Feedback ?? "", value => EditOption(item => item with { Feedback = Optional(value) }));
                form.Text($"Option {i + 1} misconception ID", option.MisconceptionId ?? "",
                    value => EditOption(item => item with { MisconceptionId = Optional(value) }));
                if (challenge.Answer.Options.Length > 2)
                {
                    form.Button($"Remove Option {i + 1}", () =>
                    {
                        EditAnswer(answer => answer with { Options = Remove(answer.Options, optionIndex) });
                        RefreshInspector();
                    });
                }
            }
            if (challenge.Answer.Options.Length < 3)
            {
                form.Button("Add Answer Option", () =>
                {
                    EditAnswer(answer => answer with { Options = [.. answer.Options, new(NextId("option", answer.Options.Select(option => option.Id)), answer.Expected)] });
                    RefreshInspector();
                });
            }
        }

        form.Multiline("Retry feedback", challenge.RetryFeedback, text => Edit(item => item with { RetryFeedback = text }));
        form.Multiline("Success feedback", challenge.SuccessFeedback, text => Edit(item => item with { SuccessFeedback = text }));
        form.Multiline("Hint", challenge.Hint ?? "", text => Edit(item => item with { Hint = Optional(text) }));
        form.Text("Retry variant group ID", challenge.VariantGroupId ?? "", id => Edit(item => item with { VariantGroupId = Optional(id) }));
        form.Flag("Prerequisite practice only", challenge.PracticeOnly, value => Edit(item => item with { PracticeOnly = value }));
        ShowVisualModel(form, challenge, Edit);
    }

    private void ShowVisualModel(MissionEditorForm form, PackChallenge challenge, Action<Func<PackChallenge, PackChallenge>> edit)
    {
        var visual = challenge.VisualModel;
        int type = visual?.Type switch { "number_line" => 1, "measurement_strip" => 2, "ratio_table" => 3, _ => 0 };
        form.Choice("Visual model", ["None", "Number line", "Measurement strip", "Ratio table"], type, selected =>
        {
            edit(item => item with
            {
                VisualModel = selected switch
                {
                    1 => new("number_line", new PackFraction(1, 4, "m"), Jumps: [1]),
                    2 => new("measurement_strip", new PackFraction(1, 4, "m"), Segments: 4, HighlightedSegments: 1),
                    3 => new("ratio_table", ColumnLabels: ["Quantity", "Amount"], Rows: [["1", "1"]]),
                    _ => null
                }
            });
            RefreshInspector();
        });
        if (visual is null)
        {
            return;
        }
        void EditVisual(Func<PackVisualModel, PackVisualModel> change) => edit(item => item with { VisualModel = change(item.VisualModel!) });
        if (type is 1 or 2)
        {
            form.Fraction("Step size (m)", visual.Step ?? new PackFraction(1, 4, "m"),
                step => EditVisual(item => item with { Step = step }), false);
        }
        switch (type)
        {
            case 1:
                form.Text("Jumps (comma-separated)", string.Join(", ", visual.Jumps ?? []),
                    jumps => EditVisual(item => item with
                    {
                        Jumps = SplitIds(jumps).Select(value => int.TryParse(value, out var parsed) ? parsed : 0).ToArray()
                    }));
                break;
            case 2:
                form.Number("Segments", visual.Segments ?? 0, value => EditVisual(item => item with { Segments = value }));
                form.Number("Highlighted segments", visual.HighlightedSegments ?? 0, value => EditVisual(item => item with { HighlightedSegments = value }));
                break;
            case 3:
                form.Text("Column labels (separate with |)", string.Join(" | ", visual.ColumnLabels ?? []),
                    text => EditVisual(item => item with { ColumnLabels = text.Split('|', StringSplitOptions.TrimEntries) }));
                form.Multiline("Rows (one row per line, separate cells with |)",
                    string.Join("\n", (visual.Rows ?? []).Select(row => string.Join(" | ", row))),
                    text => EditVisual(item => item with
                    {
                        Rows = text.Split('\n', StringSplitOptions.RemoveEmptyEntries)
                            .Select(row => row.Split('|', StringSplitOptions.TrimEntries)).ToArray()
                    }));
                break;
        }
    }

    private int SelectRow(MissionEditorForm form, string[] names, string label, Action? add, Action<int>? remove)
    {
        int section = _sections.Selected;
        int selected = Math.Min(_selectedRows[section], names.Length - 1);
        if (names.Length > 0)
        {
            form.Choice(label, names.Select(name => name.Length > 0 ? name : "(unnamed)").ToArray(), selected, index =>
            {
                _selectedRows[section] = index;
                RefreshInspector();
                UpdateMap();
            });
        }
        if (add is not null)
        {
            form.Button($"Add {label}", () =>
            {
                add();
                _selectedRows[section] = names.Length;
                RefreshInspector();
                UpdateMap();
            });
        }
        if (remove is not null && selected >= 0)
        {
            form.Button($"Remove {label}", () =>
            {
                remove(selected);
                _selectedRows[section] = Math.Max(0, selected - 1);
                RefreshInspector();
                UpdateMap();
            });
        }
        return selected;
    }

    private void ChallengeReference(MissionEditorForm form, string title, string current, Action<string> change) =>
        Reference(form, title, _draft!.Pack.Challenges.Select(challenge => challenge.Id), current, change);

    private static void Reference(MissionEditorForm form, string title, IEnumerable<string> ids, string current, Action<string> change)
    {
        var values = ids.Prepend("").Append(current).Distinct(StringComparer.Ordinal).ToArray();
        var labels = values.Select(value => value.Length == 0 ? "Choose an ID" : value).ToArray();
        form.Choice(title, labels, Array.IndexOf(values, current), index => change(values[index]));
    }

    private void UseMapTool(Tool tool)
    {
        _tools.Select((int)tool);
        SetTool(tool);
        _map.GrabFocus();
    }

    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or OverflowException)
        {
            if (_draft is not null && FocusValidationError(error.Message))
            {
                _page.ShowStatus("");
                _fieldError.Text = error.Message;
                _inspectorNotice.Show();
                _sections.GrabFocus();
            }
            else
            {
                _inspectorNotice.Hide();
                _page.ShowStatus(error.Message, warning: true);
            }
        }
    }

    private bool FocusValidationError(string message)
    {
        if (_draft?.Pack.Missions.FirstOrDefault(item => message.Contains($"mission '{item.Id}'", StringComparison.OrdinalIgnoreCase))
            is { } affectedMission)
        {
            _draft = _draft with { MissionId = affectedMission.Id };
        }
        if (FocusRow(Section.Challenges, "challenge", _draft!.Pack.Challenges.Select(challenge => challenge.Id), message) ||
            FocusRow(Section.Routes, "route", Mission.Routes.Select(route => route.Id), message) ||
            FocusRow(Section.Sites, "site", Mission.Sites.Select(site => site.Id), message) ||
            FocusRow(Section.Jobs, "job", Mission.Jobs.Select(job => job.Id), message) ||
            FocusRow(Section.Objectives, "objective", Mission.Objectives.Select(objective => objective.Id), message))
        {
            return true;
        }
        if (message.Contains("objective", StringComparison.OrdinalIgnoreCase))
        {
            SelectSection(Section.Objectives);
            return true;
        }
        else if (message.Contains("grid", StringComparison.OrdinalIgnoreCase))
        {
            SelectSection(Section.Mission);
            return true;
        }
        return false;
    }

    private bool FocusRow(Section section, string kind, IEnumerable<string> names, string message)
    {
        int index = names.ToList().FindIndex(id => message.Contains($"{kind} '{id}'", StringComparison.Ordinal));
        if (index < 0)
        {
            return false;
        }
        _selectedRows[(int)section] = index;
        SelectSection(section);
        return true;
    }

    private void Message(string text)
    {
        _page.ShowStatus(text);
        _inspectorNotice.Hide();
    }

    private static string NextId(string prefix, IEnumerable<string> ids)
    {
        var used = ids.ToHashSet(StringComparer.Ordinal);
        for (int number = 1; ; number++)
        {
            string candidate = $"{prefix}-{number}";
            if (!used.Contains(candidate))
            {
                return candidate;
            }
        }
    }

    private static string[] SplitIds(string text) => text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
    private static string? Optional(string text) => string.IsNullOrWhiteSpace(text) ? null : text;
    private static T[] Remove<T>(T[] items, int index) => items.Where((_, i) => i != index).ToArray();

    private static T[] Change<T>(T[] items, int index, Func<T, T> change)
    {
        var copy = (T[])items.Clone();
        copy[index] = change(copy[index]);
        return copy;
    }

    private static Button AddButton(Container parent, string name, Action action, bool primary = false)
    {
        var button = MenuPage.AddAction(parent, name, primary);
        button.Pressed += action;
        return button;
    }
}
