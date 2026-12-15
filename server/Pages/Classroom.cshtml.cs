using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace BridgeLab.Classroom;

public sealed class ClassroomModel(ClassroomStore store, PublishedPacks packs) : PageModel
{
    public ClassroomInfo? Classroom { get; private set; }
    public List<ClassroomInfo> Classes { get; private set; } = [];
    public List<Assignment> Assignments { get; private set; } = [];
    public List<CompletionRow> Completions { get; private set; } = [];
    public List<SkillRow> Skills { get; private set; } = [];
    public List<MisconceptionRow> Misconceptions { get; private set; } = [];
    public IEnumerable<Assignment> Choices => packs.Choices;
    private Guid TeacherId => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    public async Task<IActionResult> OnGetAsync(Guid? id, CancellationToken ct)
    {
        Classes = await store.ClassroomsAsync(TeacherId, ct);
        Classroom = id is null ? Classes.FirstOrDefault() : Classes.FirstOrDefault(item => item.Id == id);
        if (Classroom is not { } selected)
            return id.HasValue ? NotFound() : Page();

        Assignments = await store.AssignmentsAsync(selected.Id, ct);
        Completions = await store.CompletionsAsync(selected.Id, ct);
        Skills = await store.SkillsAsync(selected.Id, ct);
        Misconceptions = await store.MisconceptionsAsync(selected.Id, ct);
        return Page();
    }

    public async Task<IActionResult> OnPostAssignAsync(Guid id, string? selection, CancellationToken ct)
    {
        if (!(await store.ClassroomsAsync(TeacherId, ct)).Any(item => item.Id == id))
            return NotFound();

        var fields = selection?.Split('|');
        if (fields is not { Length: 3 } || !int.TryParse(fields[1], out int version) ||
            packs.Find(fields[0], version, fields[2]) is null)
            return BadRequest("Choose a published mission.");

        await store.AssignAsync(TeacherId, id, fields[0], version, fields[2], ct);
        return RedirectToPage(new { id });
    }

    public async Task<IActionResult> OnPostSignOutAsync()
    {
        await HttpContext.SignOutAsync();
        return RedirectToPage("/Login");
    }
}
