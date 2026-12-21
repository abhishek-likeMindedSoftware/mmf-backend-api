using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using MyMassFuture.Application.Interfaces.Services;
using MyMassFuture.Application.Services.Public;
using MyMassFuture.Application.Services.Records;
using MyMassFuture.Application.Services.WorkItems;
using MyMassFuture.Application.Tests.Data;
using MyMassFuture.Application.Tests.Fakes;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Repositories;
using MyMassFuture.Shared.Constants;
using MyMassFuture.Shared.DTOs.Claims;
using MyMassFuture.Shared.DTOs.Grid;
using MyMassFuture.Shared.DTOs.Records;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Application.Tests.Operations;

/// <summary>The student's own records: checklist, documents, messages, notifications, activity and profile. A student only ever sees their own.</summary>
public sealed class RecordServiceTests : IDisposable
{
    private static readonly DateTime Now = new(2027, 2, 15, 15, 0, 0, DateTimeKind.Utc);

    private readonly OperationsTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private sealed class MemoryStorage : IFileStorage
    {
        private readonly Dictionary<string, byte[]> _files = [];

        public async Task<string> SaveAsync(string folder, string fileName, Stream content, CancellationToken cancellationToken)
        {
            using var copy = new MemoryStream();
            await content.CopyToAsync(copy, cancellationToken);
            var key = $"{folder}/{Guid.NewGuid():N}-{fileName}";
            _files[key] = copy.ToArray();
            return key;
        }

        public Task<Stream> OpenReadAsync(string key, CancellationToken cancellationToken) =>
            _files.TryGetValue(key, out var bytes) ? Task.FromResult<Stream>(new MemoryStream(bytes)) : throw new FileNotFoundException(key);
    }

    private static readonly MemoryStorage Storage = new();

    private async Task<Guid> StudentAsync(string persona)
    {
        var account = await _host.StudentAccountAsync(persona);
        return await _host.Query(db => db.Students.Where(s => s.UserId == account.UserId).Select(s => s.Id).SingleAsync());
    }

    /// <summary>Runs <paramref name="act"/> as the student, with the services wired the way the app wires them.</summary>
    private async Task<T> As<T>(Guid studentId, Func<Records, Task<T>> act, bool preview = false)
    {
        var user = FakeCurrentUser.Student(studentId);
        user.IsPreview = preview;
        _host.Db.CurrentUser = user;
        ((FakeClock)_host.Db.Clock).UtcNow = Now;
        await using var context = _host.Db.NewContext();
        return await act(new Records(context, user, _host.Db.Clock));
    }

    private sealed class Records
    {
        public Records(TestDbContext context, FakeCurrentUser user, IClock clock)
        {
            var records = new RecordsRepository(context);
            var unit = new UnitOfWork(context);
            Tasks = new TaskService(records, new ClaimRepository(context), unit, user, clock);
            Documents = new DocumentService(records, Tasks, Storage, unit, user, clock);
            Messages = new MessageService(records, new WorkItemFactory(new WorkItemRepository(context), clock), unit, user, clock);
            Notifications = new NotificationService(records, unit, user, clock);
            Profile = new ProfileService(records, new AccountRepository(context), new WorkItemFactory(new WorkItemRepository(context), clock), unit, user, clock);
            Form = new ProfileFormService(new ProfileRepository(context), new ReferenceRepository(context), records, unit, user, clock);
            Home = new PortalHomeService(records, new ClaimRepository(context), Tasks, new PublicService(new PublicRepository(context)), unit, user, clock);
        }

        public PortalHomeService Home { get; }

        public ProfileFormService Form { get; }

        public TaskService Tasks { get; }
        public DocumentService Documents { get; }
        public MessageService Messages { get; }
        public NotificationService Notifications { get; }
        public ProfileService Profile { get; }
    }

    private static MemoryStream Pdf(string text = "%PDF-1.4 hello") => new(Encoding.ASCII.GetBytes(text));

    // ---------- checklist ----------

    [Fact]
    public async Task The_checklist_is_made_once_from_the_situation_and_never_twice()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");

        var first = (await As(maya, r => r.Tasks.ListAsync(default))).Data!;
        var second = (await As(maya, r => r.Tasks.ListAsync(default))).Data!;

        first.Select(t => t.Title).Should().Contain(["Review your offers", "Compare your top choices", "Make a cost plan"]);
        second.Should().HaveCount(first.Count);
        first.Select(t => t.Id).Should().BeEquivalentTo(second.Select(t => t.Id));
        first.Should().OnlyContain(t => !t.Title.Contains("{{"));
    }

    [Fact]
    public async Task A_student_ticks_off_their_own_tasks_but_not_the_ones_that_check_themselves()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var tasks = (await As(maya, r => r.Tasks.ListAsync(default))).Data!;

        var mine = tasks.First(t => t.CompletionMode == CompletionMode.Student);
        (await As(maya, r => r.Tasks.MarkDoneAsync(mine.Id, default))).Data!.Status.Should().Be(StudentTaskStatus.Done);

        var system = tasks.First(t => t.CompletionMode == CompletionMode.System);
        var refused = await As(maya, r => r.Tasks.MarkDoneAsync(system.Id, default));
        refused.Success.Should().BeFalse();
        refused.ErrorCode.Should().Be(ErrorCodes.TaskSystemCompletes);
    }

    [Fact]
    public async Task Steps_the_student_already_took_tick_themselves_off_and_the_rest_stay_open()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        TaskDto Find(IReadOnlyList<TaskDto> tasks, string title) => tasks.Single(t => t.Title == title);

        var before = (await As(maya, r => r.Tasks.ListAsync(default))).Data!;
        Find(before, "Review your offers").Status.Should().Be(StudentTaskStatus.NotStarted);
        Find(before, "Make a cost plan").Status.Should().Be(StudentTaskStatus.NotStarted);

        var offerId = await _host.Query(db => db.Offers.Where(o => o.StudentId == maya).Select(o => o.Id).FirstAsync());
        await _host.Query(async db =>
        {
            db.OfferStudentActions.Add(new OfferStudentAction { StudentId = maya, OfferId = offerId, FirstViewedAt = Now, LastViewedAt = Now });
            db.AffordabilityPlans.Add(new AffordabilityPlan { StudentId = maya, OfferId = offerId, LastSavedAt = Now });
            return await db.SaveChangesAsync();
        });

        var after = (await As(maya, r => r.Tasks.ListAsync(default))).Data!;
        Find(after, "Review your offers").Status.Should().Be(StudentTaskStatus.Done);
        Find(after, "Make a cost plan").Status.Should().Be(StudentTaskStatus.Done);
        // Comparing leaves no record: it stays open until the student ticks it or claims a spot.
        Find(after, "Compare your top choices").Status.Should().Be(StudentTaskStatus.NotStarted);
    }

    [Fact]
    public async Task Opening_the_email_link_finds_no_welcome_task_before_a_claim_is_submitted()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");

        var result = await As(maya, r => r.Tasks.MarkWelcomeEmailOpenedAsync(default));

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task One_student_cannot_tick_off_another_students_task()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var other = await _host.Query(db => db.Students.Where(s => s.Id != maya && s.UserId == null).Select(s => s.Id).FirstAsync());
        var task = (await As(maya, r => r.Tasks.ListAsync(default))).Data!.First(t => t.CompletionMode == CompletionMode.Student);

        var result = await As(other, r => r.Tasks.MarkDoneAsync(task.Id, default));

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(ErrorCodes.NotFound);
    }

    // ---------- documents ----------

    [Fact]
    public async Task An_upload_for_a_request_marks_it_uploaded_and_the_file_downloads_back()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var request = (await As(maya, r => r.Documents.ListAsync(default))).Data!.Requested.First();

        var upload = await As(maya, r => r.Documents.UploadAsync("transcript.pdf", 14, Pdf(), request.Id, default));

        upload.Success.Should().BeTrue(upload.Message);
        upload.Data!.Category.Should().Be(DocumentCategory.Requested);
        var after = (await As(maya, r => r.Documents.ListAsync(default))).Data!.Requested.Single(x => x.Id == request.Id);
        after.Status.Should().Be(DocumentRequestStatus.Uploaded);
        after.Uploads.Should().ContainSingle();

        var file = await As(maya, r => r.Documents.OpenAsync(upload.Data.Id, default));
        using var reader = new StreamReader(file.Data!.Content);
        (await reader.ReadToEndAsync()).Should().StartWith("%PDF");

        // This storage has no URLs, so the link tells the app to use /file.
        var link = await As(maya, r => r.Documents.LinkAsync(upload.Data.Id, false, default));
        link.Data!.Url.Should().BeNull();
        link.Data.FileName.Should().Be("transcript.pdf");
    }

    [Fact]
    public async Task A_renamed_wrong_or_oversized_file_is_refused()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");

        (await As(maya, r => r.Documents.UploadAsync("virus.exe", 5, Pdf(), null, default))).ErrorCode.Should().Be(ErrorCodes.DocTypeNotAllowed);
        (await As(maya, r => r.Documents.UploadAsync("fake.pdf", 5, Pdf("not really a pdf"), null, default))).ErrorCode.Should().Be(ErrorCodes.DocSignatureMismatch);
        (await As(maya, r => r.Documents.UploadAsync("big.pdf", 11L * 1024 * 1024, Pdf(), null, default))).ErrorCode.Should().Be(ErrorCodes.DocTooLarge);
    }

    [Fact]
    public async Task An_accepted_document_is_locked_and_another_students_file_is_not_found()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var request = (await As(maya, r => r.Documents.ListAsync(default))).Data!.Requested.First();
        var doc = (await As(maya, r => r.Documents.UploadAsync("a.pdf", 14, Pdf(), request.Id, default))).Data!;
        var other = await _host.Query(db => db.Students.Where(s => s.Id != maya).Select(s => s.Id).FirstAsync());

        (await As(other, r => r.Documents.OpenAsync(doc.Id, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await As(other, r => r.Documents.LinkAsync(doc.Id, false, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await As(other, r => r.Documents.DeleteAsync(doc.Id, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);

        await _host.Query(async db =>
        {
            (await db.DocumentRequests.SingleAsync(x => x.Id == request.Id)).Status = DocumentRequestStatus.Accepted;
            await db.SaveChangesAsync();
            return 0;
        });
        var locked = await As(maya, r => r.Documents.DeleteAsync(doc.Id, default));
        locked.Success.Should().BeFalse();
        locked.ErrorCode.Should().Be(ErrorCodes.DocLocked);
        (await As(maya, r => r.Documents.UploadAsync("b.pdf", 14, Pdf(), request.Id, default))).ErrorCode.Should().Be(ErrorCodes.DocLocked);
    }

    [Fact]
    public async Task Accepting_a_request_completes_its_checklist_task()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var request = (await As(maya, r => r.Documents.ListAsync(default))).Data!.Requested.First();
        (await As(maya, r => r.Tasks.ListAsync(default))).Data!.Single(t => t.Title == request.Title).Status.Should().Be(StudentTaskStatus.NotStarted);

        await _host.Query(async db =>
        {
            (await db.DocumentRequests.SingleAsync(x => x.Id == request.Id)).Status = DocumentRequestStatus.Accepted;
            await db.SaveChangesAsync();
            return 0;
        });

        (await As(maya, r => r.Tasks.ListAsync(default))).Data!.Single(t => t.Title == request.Title).Status.Should().Be(StudentTaskStatus.Done);
    }

    // ---------- messages ----------

    [Fact]
    public async Task A_question_makes_a_thread_and_a_work_item_and_a_closed_thread_takes_no_reply()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var slug = await _host.Query(db => db.Offers.Where(o => o.StudentId == maya).Select(o => o.Institution.Slug).FirstAsync());

        var created = await As(maya, r => r.Messages.CreateAsync(new NewThreadRequest(slug, null, "Campus visit", "Can I visit in March?"), default));

        created.Success.Should().BeTrue(created.Message);
        created.Data!.Messages.Should().ContainSingle().Which.SenderLabel.Should().Be("You");
        (await _host.Query(db => db.WorkQueueItems.AnyAsync(w => w.Type == WorkItemType.StudentQuestion && w.RelatedEntityId == created.Data.Id))).Should().BeTrue();

        (await As(maya, r => r.Messages.PostAsync(created.Data.Id, new PostMessageRequest("Thank you", null), default))).Data!.Messages.Should().HaveCount(2);
        (await As(maya, r => r.Messages.PostAsync(created.Data.Id, new PostMessageRequest("x", null), default))).Success.Should().BeFalse();

        await _host.Query(async db =>
        {
            (await db.MessageThreads.SingleAsync(t => t.Id == created.Data.Id)).Status = ThreadStatus.Closed;
            await db.SaveChangesAsync();
            return 0;
        });
        (await As(maya, r => r.Messages.PostAsync(created.Data.Id, new PostMessageRequest("Hello?", null), default))).ErrorCode.Should().Be(ErrorCodes.ThreadClosed);
    }

    [Fact]
    public async Task Unread_staff_messages_are_counted_and_cleared_when_read_and_a_thread_is_private_to_its_student()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var threads = (await As(maya, r => r.Messages.ListAsync(default))).Data!;
        var unread = threads.First(t => t.UnreadCount > 0);
        var other = await _host.Query(db => db.Students.Where(s => s.Id != maya).Select(s => s.Id).FirstAsync());

        (await As(other, r => r.Messages.GetAsync(unread.Id, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await As(maya, r => r.Messages.MarkReadAsync(unread.Id, default))).Success.Should().BeTrue();
        (await As(maya, r => r.Messages.ListAsync(default))).Data!.Single(t => t.Id == unread.Id).UnreadCount.Should().Be(0);
    }

    // ---------- notifications and activity ----------

    [Fact]
    public async Task Notifications_page_in_and_read_all_clears_the_unread_ones()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");

        var page = (await As(maya, r => r.Notifications.ListAsync(1, default))).Data!;
        page.Items.Should().Contain(n => n.ReadAt == null);

        await As(maya, r => r.Notifications.MarkAllReadAsync(default));
        (await As(maya, r => r.Notifications.ListAsync(1, default))).Data!.Items.Should().OnlyContain(n => n.ReadAt != null);
    }

    [Fact]
    public async Task Deadline_reminders_stay_in_the_portal_and_texts_need_a_mobile_number()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var prefs = (await As(maya, r => r.Notifications.PreferencesAsync(default))).Data!;
        prefs.Items.Should().HaveCount(Enum.GetValues<NotificationType>().Length);

        var off = new NotificationPreferencesDto(prefs.Items.Select(i => i.Type == NotificationType.Deadline ? i with { InApp = false } : i).ToList(), prefs.ReminderDays, prefs.SmsAvailable);
        (await As(maya, r => r.Notifications.SavePreferencesAsync(off, default))).ErrorCode.Should().Be(ErrorCodes.NotifyDeadlineInAppLocked);

        var jordan = await _host.Query(db => db.Students.Where(s => s.MobilePhone == null && !s.SmsOptIn).Select(s => s.Id).FirstAsync());
        var jordanPrefs = (await As(jordan, r => r.Notifications.PreferencesAsync(default))).Data!;
        var text = new NotificationPreferencesDto(jordanPrefs.Items.Select(i => i with { Sms = true }).ToList(), jordanPrefs.ReminderDays, jordanPrefs.SmsAvailable);
        (await As(jordan, r => r.Notifications.SavePreferencesAsync(text, default))).ErrorCode.Should().Be(ErrorCodes.NotifySmsNeedsMobile);
    }

    [Fact]
    public async Task Activity_lists_only_this_students_events_and_filters_by_kind()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        await As(maya, r => r.Profile.UpdateContactAsync(new UpdateContactRequest("May", "maya@example.org", "(978) 555-0142", true, "en"), default));

        var all = (await As(maya, r => r.Notifications.ActivityAsync(null, 1, default))).Data!;
        var profile = (await As(maya, r => r.Notifications.ActivityAsync("Profile", 1, default))).Data!;
        var claims = (await As(maya, r => r.Notifications.ActivityAsync("Claims", 1, default))).Data!;

        all.Items.Should().Contain(e => e.EventType == ClaimEventType.ProfileUpdated);
        profile.Items.Should().OnlyContain(e => e.EventType == ClaimEventType.ProfileUpdated || e.EventType == ClaimEventType.DocumentUploaded);
        claims.Items.Should().NotContain(e => e.EventType == ClaimEventType.ProfileUpdated);
    }

    /// <summary>Gives the student submitted claims at their first <paramref name="count"/> direct admission colleges, under the claim limit given.</summary>
    private Task HoldClaimsAsync(Guid studentId, int count, int? limit) =>
        _host.Query(async db =>
        {
            (await db.ProgramSettings.SingleAsync()).MaxActiveClaims = limit;
            var offers = await db.Offers
                .Where(o => o.StudentId == studentId && o.Status == OfferStatus.Available && o.OfferType == OfferType.DirectAdmission)
                .OrderBy(o => o.Institution.Slug).Take(count).ToListAsync();
            for (var i = 0; i < offers.Count; i++)
            {
                db.Claims.Add(new Claim
                {
                    ClaimNumber = $"DA-2027-90000{i + 1}", StudentId = studentId, OfferId = offers[i].Id, InstitutionId = offers[i].InstitutionId,
                    TermId = offers[i].TermId, Status = ClaimStatus.Submitted, CurrentStep = 6, LastSavedAt = Now, SubmittedAt = Now.AddMinutes(i),
                });
                offers[i].Status = OfferStatus.Claimed;
            }

            return await db.SaveChangesAsync();
        });

    [Fact]
    public async Task Activity_lists_every_claim_the_student_holds_with_its_tracker_and_actions()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        await HoldClaimsAsync(maya, 2, limit: null);

        var activity = (await As(maya, r => r.Notifications.ActivityAsync(null, 1, default))).Data!;

        activity.Claims.Select(c => c.ClaimNumber).Should().Equal("DA-2027-900002", "DA-2027-900001");
        activity.Claims.Should().OnlyContain(c => c.Tracker.Steps.Count > 0 && c.ChangeOptions != null);
        activity.Tracker.Should().NotBeNull();
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(3, true)]
    [InlineData(2, false)]
    public async Task Home_offers_another_claim_only_under_the_limit(int? limit, bool canClaimMore)
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        await HoldClaimsAsync(maya, 2, limit);

        var home = (await As(maya, r => r.Home.HomeAsync(default))).Data!;

        home.ActiveClaims.Should().HaveCount(2);
        home.MaxActiveClaims.Should().Be(limit);
        home.CanClaimMore.Should().Be(canClaimMore);
    }

    // ---------- profile ----------

    [Fact]
    public async Task Contact_changes_are_checked_and_saved()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");

        var bad = await As(maya, r => r.Profile.UpdateContactAsync(new UpdateContactRequest(null, "not-an-email", "12", null, null), default));
        bad.Success.Should().BeFalse();

        var good = await As(maya, r => r.Profile.UpdateContactAsync(new UpdateContactRequest("May", "may@example.org", "(978) 555-0199", true, "es"), default));
        good.Success.Should().BeTrue(good.Message);
        var stored = await _host.Query(db => db.Students.SingleAsync(s => s.Id == maya));
        stored.PreferredName.Should().Be("May");
        (await _host.Query(db => db.Students.Where(s => s.Id == maya).Select(s => s.User!.DisplayName).SingleAsync()))
            .Should().Be($"May {stored.LastName}");
        stored.MobilePhone.Should().Be("+19785550199");
        stored.PreferredLanguage.Should().Be("es");

        var noPhone = await As(maya, r => r.Profile.UpdateContactAsync(new UpdateContactRequest("May", null, null, true, null), default));
        noPhone.ErrorCode.Should().Be(ErrorCodes.NotifySmsNeedsMobile);
    }

    [Fact]
    public async Task A_correction_needs_a_reason_and_only_one_can_be_open_for_a_field_and_it_reaches_the_work_queue()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");

        (await As(maya, r => r.Profile.RequestCorrectionAsync(new CorrectionRequest("LastName", "Lee", "short", null), default))).ErrorCode.Should().Be(ErrorCodes.ProfileReasonLength);
        var first = await As(maya, r => r.Profile.RequestCorrectionAsync(new CorrectionRequest("LastName", "Santos-Lee", "I changed my name last month.", null), default));
        first.Success.Should().BeTrue(first.Message);
        first.Data!.Sections.SelectMany(s => s.Fields).Single(f => f.FieldName == "LastName").PendingCorrection.Should().NotBeNull();

        var again = await As(maya, r => r.Profile.RequestCorrectionAsync(new CorrectionRequest("LastName", "Other", "Another reason that is long.", null), default));
        again.ErrorCode.Should().Be(ErrorCodes.ProfileCorrectionOpen);
        (await _host.Query(db => db.WorkQueueItems.CountAsync(w => w.Type == WorkItemType.ProfileCorrection && w.StudentId == maya))).Should().Be(1);
        (await As(maya, r => r.Profile.RequestCorrectionAsync(new CorrectionRequest("Sasid", "1", "Trying a field that is not allowed.", null), default))).Success.Should().BeFalse();
    }

    [Fact]
    public async Task Preferences_keep_up_to_three_priorities_and_remember_regions()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");

        var tooMany = new PreferencesDto(["Cost", "Housing", "Size", "Transfer"], ["STEM"], [], null);
        (await As(maya, r => r.Profile.SavePreferencesAsync(tooMany, default))).Success.Should().BeFalse();

        var saved = await As(maya, r => r.Profile.SavePreferencesAsync(new PreferencesDto(["Size", "Cost"], ["STEM", "ARTS"], ["MetroBoston", "Nowhere"], HousingInterest.Commute), default));
        saved.Success.Should().BeTrue(saved.Message);
        var back = (await As(maya, r => r.Profile.PreferencesAsync(default))).Data!;
        back.Priorities.Should().Equal("Size", "Cost");
        back.InterestAreaCodes.Should().BeEquivalentTo("STEM", "ARTS");
        back.RegionCodes.Should().Equal("MetroBoston");
        back.HousingInterest.Should().Be(HousingInterest.Commute);
    }

    [Fact]
    public async Task A_preview_session_can_read_but_never_change_anything()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");

        (await As(maya, r => r.Profile.GetAsync(default), preview: true)).Success.Should().BeTrue();
        (await As(maya, r => r.Profile.UpdateContactAsync(new UpdateContactRequest("May", null, null, null, null), default), preview: true)).ErrorCode.Should().Be(ErrorCodes.PreviewReadOnly);
        (await As(maya, r => r.Documents.UploadAsync("a.pdf", 14, Pdf(), null, default), preview: true)).ErrorCode.Should().Be(ErrorCodes.PreviewReadOnly);
        (await As(maya, r => r.Messages.CreateAsync(new NewThreadRequest(null, null, "Hi", "Hello there"), default), preview: true)).ErrorCode.Should().Be(ErrorCodes.PreviewReadOnly);
    }

    // ---------- the staff side ----------

    private sealed class RecordingNotifier : IMessageNotifier
    {
        public List<string> Told { get; } = [];

        public Task StudentAsync(Guid studentId, Guid threadId, CancellationToken cancellationToken) { Told.Add("student"); return Task.CompletedTask; }

        public Task StaffAsync(Guid? institutionId, Guid threadId, CancellationToken cancellationToken) { Told.Add("staff"); return Task.CompletedTask; }
    }

    private static FakeCurrentUser CollegeUser(Guid institutionId)
    {
        var user = FakeCurrentUser.Staff("college.user", RoleConstants.InstitutionUser);
        user.InstitutionId = institutionId;
        user.ActorType = ActorType.Institution;
        return user;
    }

    private async Task<T> AsStaff<T>(FakeCurrentUser user, Func<TestDbContext, Task<T>> act)
    {
        _host.Db.CurrentUser = user;
        ((FakeClock)_host.Db.Clock).UtcNow = Now;
        await using var context = _host.Db.NewContext();
        return await act(context);
    }

    [Fact]
    public async Task Staff_reply_reaches_the_student_and_a_college_only_sees_its_own_conversations()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var college = await _host.Query(db => db.Offers.Where(o => o.StudentId == maya).Select(o => o.InstitutionId).FirstAsync());
        var otherCollege = await _host.Query(db => db.Institutions.Where(i => i.Id != college).Select(i => i.Id).FirstAsync());
        var slug = await _host.Query(db => db.Institutions.Where(i => i.Id == college).Select(i => i.Slug).SingleAsync());
        var thread = (await As(maya, r => r.Messages.CreateAsync(new NewThreadRequest(slug, null, "Orientation", "When is orientation?"), default))).Data!;
        var luis = await _host.LuisAsync();
        var notifier = new RecordingNotifier();
        ConsoleMessageService Messages(TestDbContext c, FakeCurrentUser u) => new(new RecordsRepository(c), new UnitOfWork(c), notifier, u, _host.Db.Clock, ClaimServices.Emails(c));

        var inbox = await AsStaff(luis, c => Messages(c, luis).ListAsync(default));
        inbox.Data!.Should().Contain(t => t.Id == thread.Id && t.UnreadCount == 1);

        var reply = await AsStaff(luis, c => Messages(c, luis).ReplyAsync(thread.Id, new ReplyRequest("Orientation is in August."), default));
        reply.Success.Should().BeTrue(reply.Message);
        notifier.Told.Should().Contain("student");
        var seen = (await As(maya, r => r.Messages.GetAsync(thread.Id, default))).Data!;
        seen.Messages.Last().SenderLabel.Should().Be("DHE");
        seen.UnreadCount.Should().Be(1);
        (await _host.Query(db => db.Notifications.AnyAsync(n => n.StudentId == maya && n.Type == NotificationType.Message && n.Title.Contains("DHE")))).Should().BeTrue();

        var right = CollegeUser(college);
        var wrong = CollegeUser(otherCollege);
        (await AsStaff(right, c => Messages(c, right).GetAsync(thread.Id, default))).Success.Should().BeTrue();
        (await AsStaff(wrong, c => Messages(c, wrong).GetAsync(thread.Id, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await AsStaff(wrong, c => Messages(c, wrong).ListAsync(default))).Data!.Should().NotContain(t => t.Id == thread.Id);
        (await AsStaff(wrong, c => Messages(c, wrong).ReplyAsync(thread.Id, new ReplyRequest("Hello there"), default))).ErrorCode.Should().Be(ErrorCodes.NotFound);

        var closed = await AsStaff(luis, c => Messages(c, luis).SetClosedAsync(thread.Id, true, default));
        closed.Data!.Status.Should().Be(ThreadStatus.Closed);
        (await AsStaff(luis, c => Messages(c, luis).ReplyAsync(thread.Id, new ReplyRequest("Still there?"), default))).ErrorCode.Should().Be(ErrorCodes.ThreadClosed);
    }

    [Fact]
    public async Task A_student_cannot_use_the_staff_inbox()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var student = FakeCurrentUser.Student(maya);

        var result = await AsStaff(student, c => new ConsoleMessageService(new RecordsRepository(c), new UnitOfWork(c), new NullMessageNotifier(), student, _host.Db.Clock, ClaimServices.Emails(c)).ListAsync(default));

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task Staff_request_review_and_send_back_documents_and_a_college_only_asks_its_own_students()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var sasid = await _host.Query(db => db.Students.Where(s => s.Id == maya).Select(s => s.Sasid).SingleAsync());
        var college = await _host.Query(db => db.Offers.Where(o => o.StudentId == maya).Select(o => o.InstitutionId).FirstAsync());
        var noOffer = await _host.Query(db => db.Institutions.Where(i => !db.Offers.Any(o => o.StudentId == maya && o.InstitutionId == i.Id)).Select(i => i.Id).FirstAsync());
        var luis = await _host.LuisAsync();

        var created = await AsStaff(luis, c => Docs(c, luis).CreateAsync(new CreateDocumentRequestRequest(sasid, "Immunization record", "A photo is fine.", null), default));
        created.Success.Should().BeTrue(created.Message);
        created.Data!.Request.RequestedBy.Should().Be("DHE");

        // The student's side sees it, and there is nothing to review until they upload.
        (await As(maya, r => r.Documents.ListAsync(default))).Data!.Requested.Should().Contain(r => r.Title == "Immunization record");
        (await AsStaff(luis, c => Docs(c, luis).AcceptAsync(created.Data.Request.Id, default))).ErrorCode.Should().Be(ErrorCodes.DocLocked);

        await As(maya, r => r.Documents.UploadAsync("record.pdf", 14, Pdf(), created.Data.Request.Id, default));
        (await AsStaff(luis, c => Docs(c, luis).ReturnAsync(created.Data.Request.Id, new ReturnDocumentRequest("short"), default))).ErrorCode.Should().Be(ErrorCodes.ReasonRequired);
        var sentBack = await AsStaff(luis, c => Docs(c, luis).ReturnAsync(created.Data.Request.Id, new ReturnDocumentRequest("The photo is too blurry to read."), default));
        sentBack.Data!.Request.Status.Should().Be(DocumentRequestStatus.Returned);
        (await As(maya, r => r.Documents.ListAsync(default))).Data!.Requested.Single(r => r.Id == created.Data.Request.Id).ReturnReason.Should().Contain("blurry");

        await As(maya, r => r.Documents.UploadAsync("record2.pdf", 14, Pdf(), created.Data.Request.Id, default));
        (await AsStaff(luis, c => Docs(c, luis).AcceptAsync(created.Data.Request.Id, default))).Data!.Request.Status.Should().Be(DocumentRequestStatus.Accepted);

        var other = CollegeUser(noOffer);
        (await AsStaff(other, c => Docs(c, other).CreateAsync(new CreateDocumentRequestRequest(sasid, "Housing form", null, null), default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        var own = CollegeUser(college);
        var fromCollege = await AsStaff(own, c => Docs(c, own).CreateAsync(new CreateDocumentRequestRequest(sasid, "Housing form", null, null), default));
        fromCollege.Success.Should().BeTrue(fromCollege.Message);
        (await AsStaff(other, c => Docs(c, other).GetPageAsync(new GridQuery(), default))).Data!.Items.Should().BeEmpty();
        (await AsStaff(other, c => Docs(c, other).AcceptAsync(fromCollege.Data!.Request.Id, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
    }

    [Fact]
    public async Task The_request_picker_lists_a_colleges_claimed_students_and_every_student_for_staff()
    {
        await _host.SeedAsync();
        var luis = await _host.LuisAsync();
        var readOnly = await _host.ReadOnlyAsync();

        // Two students with an offer at one college and no claim yet: one claims (Delivered), the other only started (Draft).
        Guid college, claimed, draftOnly;
        await using (var db = _host.Db.NewContext())
        {
            var offers = await db.Offers
                .Where(o => o.Term.IsCurrent && o.Status == OfferStatus.Available && !db.Claims.Any(c => c.StudentId == o.StudentId))
                .OrderBy(o => o.InstitutionId).ThenBy(o => o.Id)
                .Select(o => new { o.Id, o.StudentId, o.InstitutionId, o.TermId })
                .ToListAsync();
            var group = offers.GroupBy(o => o.InstitutionId).First(g => g.Select(o => o.StudentId).Distinct().Count() >= 2).ToList();
            var first = group[0];
            var second = group.First(o => o.StudentId != first.StudentId);
            college = first.InstitutionId;
            claimed = first.StudentId;
            draftOnly = second.StudentId;
            db.Claims.Add(new Claim
            {
                ClaimNumber = "DA-2027-99801", StudentId = first.StudentId, OfferId = first.Id, InstitutionId = college, TermId = first.TermId,
                Status = ClaimStatus.Delivered, LastSavedAt = Now, SubmittedAt = Now,
            });
            db.Claims.Add(new Claim
            {
                ClaimNumber = "DA-2027-99802", StudentId = second.StudentId, OfferId = second.Id, InstitutionId = college, TermId = second.TermId,
                Status = ClaimStatus.Draft, LastSavedAt = Now,
            });
            await db.SaveChangesAsync();
        }

        var expected = await _host.Query(db => db.Claims
            .Where(c => c.InstitutionId == college && (c.Status == ClaimStatus.Submitted || c.Status == ClaimStatus.Delivered || c.Status == ClaimStatus.Acknowledged))
            .Select(c => c.StudentId).Distinct().ToListAsync());

        var own = CollegeUser(college);
        var fromCollege = (await AsStaff(own, c => Docs(c, own).GetStudentOptionsAsync(null, default))).Data!;
        fromCollege.Select(o => o.StudentId).Should().BeEquivalentTo(expected);
        fromCollege.Should().Contain(o => o.StudentId == claimed && o.Detail.StartsWith("Claim DA-2027-99801, Delivered"));
        fromCollege.Should().NotContain(o => o.StudentId == draftOnly).And.OnlyContain(o => !o.Detail.Contains("SASID"));

        var byClaim = (await AsStaff(own, c => Docs(c, own).GetStudentOptionsAsync("99801", default))).Data!;
        byClaim.Should().ContainSingle().Which.StudentId.Should().Be(claimed);

        // Another college sees none of them.
        var otherCollege = await _host.Query(db => db.Institutions.Where(i => i.Id != college).Select(i => i.Id).FirstAsync());
        var other = CollegeUser(otherCollege);
        (await AsStaff(other, c => Docs(c, other).GetStudentOptionsAsync(null, default))).Data!.Select(o => o.StudentId).Should().NotContain(claimed);

        // DHE staff pick from every student, told apart by the SASID's last digits; a long list is capped and a search narrows it.
        var all = (await AsStaff(luis, c => Docs(c, luis).GetStudentOptionsAsync(null, default))).Data!;
        all.Should().HaveCount(50).And.OnlyContain(o => o.Detail.StartsWith("SASID ending "));
        var name = await _host.Query(db => db.Students.Where(s => s.Id == draftOnly).Select(s => s.LastName).SingleAsync());
        (await AsStaff(luis, c => Docs(c, luis).GetStudentOptionsAsync(name, default))).Data!.Should().Contain(o => o.StudentId == draftOnly);

        (await AsStaff(readOnly, c => Docs(c, readOnly).GetStudentOptionsAsync(null, default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
    }

    private ConsoleDocumentService Docs(TestDbContext context, FakeCurrentUser user) =>
        new(new RecordsRepository(context), Storage, new UnitOfWork(context), user, _host.Db.AuditContext, _host.Db.Clock, _host.Grid(context), ClaimServices.Emails(context));

    [Fact]
    public async Task The_request_grid_detail_and_file_are_scoped_to_the_college_and_read_only_staff_only_look()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya-fresh");
        var sasid = await _host.Query(db => db.Students.Where(s => s.Id == maya).Select(s => s.Sasid).SingleAsync());
        var college = await _host.Query(db => db.Offers.Where(o => o.StudentId == maya).Select(o => o.InstitutionId).FirstAsync());
        var otherCollege = await _host.Query(db => db.Institutions.Where(i => i.Id != college).Select(i => i.Id).FirstAsync());
        var own = CollegeUser(college);
        var other = CollegeUser(otherCollege);
        var luis = await _host.LuisAsync();
        var readOnly = await _host.ReadOnlyAsync();

        var created = (await AsStaff(own, c => Docs(c, own).CreateAsync(new CreateDocumentRequestRequest(sasid, "Housing form", null, null), default))).Data!;
        created.Actions.Should().OnlyContain(a => !a.Allowed);
        var upload = (await As(maya, r => r.Documents.UploadAsync("housing.pdf", 14, Pdf(), created.Request.Id, default))).Data!;

        // The grid: the college sees its own request with Accept open; DHE sees it too; another college sees nothing.
        var page = (await AsStaff(own, c => Docs(c, own).GetPageAsync(new GridQuery(), default))).Data!;
        page.Items.Should().ContainSingle(r => r.Id == created.Request.Id && r.CanReview && r.UploadCount == 1 && r.UploadedFileName == "housing.pdf");
        (await AsStaff(luis, c => Docs(c, luis).GetPageAsync(new GridQuery(), default))).Data!.Items.Should().Contain(r => r.Id == created.Request.Id);
        (await AsStaff(readOnly, c => Docs(c, readOnly).GetPageAsync(new GridQuery(), default))).Data!.Items.Should().Contain(r => r.Id == created.Request.Id && !r.CanReview);

        // The detail lists the upload; Read-only staff see it with the actions closed and cannot review.
        var detail = (await AsStaff(own, c => Docs(c, own).GetAsync(created.Request.Id, default))).Data!;
        detail.Uploads.Should().ContainSingle(d => d.Id == upload.Id);
        detail.Actions.Should().OnlyContain(a => a.Allowed);
        var looked = (await AsStaff(readOnly, c => Docs(c, readOnly).GetAsync(created.Request.Id, default))).Data!;
        looked.Actions.Should().OnlyContain(a => !a.Allowed);
        (await AsStaff(readOnly, c => Docs(c, readOnly).AcceptAsync(created.Request.Id, default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await AsStaff(readOnly, c => Docs(c, readOnly).CreateAsync(new CreateDocumentRequestRequest(sasid, "Another form", null, null), default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
        (await AsStaff(other, c => Docs(c, other).GetAsync(created.Request.Id, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);

        // The file by its id: the college and DHE open it, and each open is audited; another college gets not found.
        var opened = await AsStaff(own, c => Docs(c, own).OpenDocumentAsync(upload.Id, default));
        opened.Success.Should().BeTrue(opened.Message);
        await opened.Data!.Content.DisposeAsync();
        (await AsStaff(other, c => Docs(c, other).OpenDocumentAsync(upload.Id, default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await AsStaff(other, c => Docs(c, other).OpenDocumentAsync(Guid.NewGuid(), default))).ErrorCode.Should().Be(ErrorCodes.NotFound);
        (await _host.Query(db => db.AuditLogs.CountAsync(a => a.Action == ConsoleDocumentService.AuditOpened && a.EntityId == upload.Id))).Should().Be(1);

        // A student cannot use the staff side.
        var student = FakeCurrentUser.Student(maya);
        (await AsStaff(student, c => Docs(c, student).GetPageAsync(new GridQuery(), default))).ErrorCode.Should().Be(ErrorCodes.Forbidden);
    }

    [Fact]
    public async Task One_profile_card_saves_on_its_own_and_checks_only_its_own_questions()
    {
        await _host.SeedAsync();
        var maya = await StudentAsync("maya");
        static ClaimFormValuesRequest Card(string sectionKey, Dictionary<string, JsonElement> values) => new() { SectionKey = sectionKey, Values = values };

        var unknown = await As(maya, r => r.Form.SaveAsync(Card("no_such_card", []), default));
        unknown.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        unknown.Errors.Should().ContainKey("sectionKey");

        // "Will you be the first in your family" is required in the About you card.
        var missing = await As(maya, r => r.Form.SaveAsync(Card("about_you", []), default));
        missing.ErrorCode.Should().Be(ErrorCodes.ValidationFailed);
        missing.Errors.Should().ContainKey("first_generation");

        var values = new Dictionary<string, JsonElement>
        {
            ["first_generation"] = JsonSerializer.SerializeToElement(false),
            ["has_siblings_in_college"] = JsonSerializer.SerializeToElement(false),
        };
        var saved = await As(maya, r => r.Form.SaveAsync(Card("about_you", values), default));
        saved.Success.Should().BeTrue(saved.Message);
        (await _host.Query(db => db.ProfileAnswers.Where(a => a.StudentId == maya && a.Question.QuestionKey == "first_generation").Select(a => a.ValueBool).SingleAsync()))
            .Should().BeFalse();
    }
}
