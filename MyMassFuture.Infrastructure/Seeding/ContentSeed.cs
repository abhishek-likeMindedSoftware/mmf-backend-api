using MyMassFuture.Application.Common;
using MyMassFuture.Core.Entities;
using MyMassFuture.Infrastructure.Data;
using MyMassFuture.Shared.Enums;

namespace MyMassFuture.Infrastructure.Seeding;

/// <summary>
/// Step 2 of the seed (adds the rows; the caller saves): content blocks, acknowledgments, consents, email templates, field policies, identity questions and
/// task templates (06-seed-data.md "Content to seed"). Everything is Published. Profile templates come in task B7a and the
/// DOCX document templates in task B9.
/// </summary>
internal static class ContentSeed
{
    private const string English = "en";
    private const string Spanish = "es";
    private const string FromDese = "From DESE";
    private const string FromAccount = "From your account";
    private const string YouAddedThis = "You added this";

    public static void Add(MyMassFutureDbContext db, DateTime publishedAt)
    {
        db.ContentBlocks.AddRange(ContentBlocks().Select(b => Published(b, publishedAt)));
        db.AcknowledgmentTemplates.AddRange(Acknowledgments().Select(a => Published(a, publishedAt)));
        db.ConsentTemplates.AddRange(Consents().Select(c => Published(c, publishedAt)));
        db.EmailTemplates.AddRange(EmailTemplates().Select(e => Published(e, publishedAt)));
        db.FieldPolicies.AddRange(FieldPolicies());
        db.IdentityQuestions.AddRange(IdentityQuestions());
        db.TaskTemplates.AddRange(TaskTemplates());
    }

    private static T Published<T>(T content, DateTime publishedAt)
        where T : VersionedContent
    {
        content.Status = PublishStatus.Published;
        content.PublishedAt = publishedAt;
        return content;
    }

    // ---------------------------------------------------------------- Content blocks

    private static IEnumerable<ContentBlock> ContentBlocks()
    {
        yield return Block(ContentBlockKeys.LandingFaq, "landing", English, "Common questions", Faq(
            ("Do I have to apply?", "No. If you have a Direct Admissions offer, the college has already admitted you. You only need to claim your spot by the deadline."),
            ("What is Direct Admissions?", "Massachusetts public colleges admit high school seniors using the records their school already shares with the state. You see your offers here and choose one."),
            ("Does it cost anything to claim my spot?", "No. Claiming your spot is free. Costs in the portal are estimates to help you plan."),
            ("Can I claim more than one offer?", "No. You can hold one claimed spot at a time. You can change your choice before the change deadline."),
            ("When do I need to decide?", "Claim your spot by the deadline shown on your home page. We send reminders before it."),
            ("Can my parent or guardian see my offers?", "Yes, if you invite them. You choose what they can see, and you can remove their access at any time.")));

        yield return Block(ContentBlockKeys.LandingFaq, "landing", Spanish, "Preguntas frecuentes", Faq(
            ("¿Tengo que presentar una solicitud?", "No. Si tienes una oferta de Admisión Directa, la universidad ya te admitió. Solo tienes que reservar tu lugar antes de la fecha límite."),
            ("¿Qué es la Admisión Directa?", "Las universidades públicas de Massachusetts admiten a estudiantes del último año con los registros que su escuela ya comparte con el estado. Aquí ves tus ofertas y eliges una."),
            ("¿Cuesta algo reservar mi lugar?", "No. Reservar tu lugar es gratis. Los costos del portal son estimaciones para ayudarte a planificar."),
            ("¿Puedo reservar más de una oferta?", "No. Puedes tener un solo lugar reservado a la vez. Puedes cambiar tu elección antes de la fecha límite de cambios."),
            ("¿Cuándo tengo que decidir?", "Reserva tu lugar antes de la fecha límite que aparece en tu página de inicio. Te enviamos recordatorios antes."),
            ("¿Mi madre, padre o tutor puede ver mis ofertas?", "Sí, si los invitas. Tú eliges lo que pueden ver y puedes quitarles el acceso en cualquier momento.")));

        yield return Block(ContentBlockKeys.WelcomeIntro, "welcome", English, "Welcome to MyMassFuture",
            "You have been admitted to one or more Massachusetts public colleges. Here you can review your offers, compare estimated costs and claim one spot.\n\n"
            + "Start by telling us what matters most to you. It takes about two minutes, and you can change it later.");

        yield return Block(ContentBlockKeys.ClaimNextSteps, "claim", English, "What happens next",
            "1. We send your claim to {{institution}}.\n"
            + "2. The college tells us when they receive it. You will see this in your activity.\n"
            + "3. Watch for a welcome email from {{institution}} with your next steps.\n\n"
            + "Your checklist shows what to do before classes start.");

        yield return Block(ContentBlockKeys.PlannerDisclaimer, "planner", English, "About these figures",
            "The Cost Planner is for planning only. Every figure is an estimate or a sample figure. Your plan does not change your offer or any aid. "
            + "Your college sends your official costs and aid.");

        yield return Block(ContentBlockKeys.HelpFaq, "help", English, "Help", Faq(
            ("How do I find my record?", "Sign in, then enter your legal first name, last name and date of birth as your high school has them."),
            ("Why can't the portal find my record?", "Check the spelling and your date of birth, and use the name your school has on file. After two tries, we show you how to get help."),
            ("What are the identity questions?", "Three multiple-choice questions about your school and address. They help us make sure the record is yours."),
            ("My record is locked. What do I do?", "Contact DHE using the details on this page. A staff member checks your information and unlocks your record."),
            ("How do I compare offers?", "Go to My Offers, choose up to three offers and select Compare."),
            ("Are the costs in the portal final?", "No. Costs are estimates or sample figures. Your college sends your official costs and aid."),
            ("How do I claim my spot?", "Open an offer and select Claim my spot. Follow the steps, then submit."),
            ("Can I change my mind after I claim?", "Yes. You can withdraw or change your choice before the change deadline shown on your claim."),
            ("How do I invite a parent or guardian?", "Go to Family access, enter their email and choose what they can see. They get an email with a link."),
            ("Some information in my profile is wrong. How do I fix it?", "Open My profile. Next to information from your school, select Request a correction and tell us what is wrong.")));

        yield return Block(ContentBlockKeys.HelpFaq, "help", Spanish, "Ayuda", Faq(
            ("¿Cómo encuentro mi registro?", "Inicia sesión y escribe tu nombre legal, tu apellido y tu fecha de nacimiento como los tiene tu escuela secundaria."),
            ("¿Por qué el portal no encuentra mi registro?", "Revisa la ortografía y tu fecha de nacimiento, y usa el nombre que tiene tu escuela. Después de dos intentos, te mostramos cómo obtener ayuda."),
            ("¿Qué son las preguntas de identidad?", "Tres preguntas de opción múltiple sobre tu escuela y tu dirección. Nos ayudan a confirmar que el registro es tuyo."),
            ("Mi registro está bloqueado. ¿Qué hago?", "Comunícate con DHE con los datos de esta página. Una persona del equipo revisa tu información y desbloquea tu registro."),
            ("¿Cómo comparo ofertas?", "Ve a Mis ofertas, elige hasta tres ofertas y selecciona Comparar."),
            ("¿Los costos del portal son definitivos?", "No. Los costos son estimaciones o cifras de ejemplo. Tu universidad te envía tus costos y tu ayuda oficiales."),
            ("¿Cómo reservo mi lugar?", "Abre una oferta y selecciona Reservar mi lugar. Sigue los pasos y envíala."),
            ("¿Puedo cambiar de opinión después de reservar?", "Sí. Puedes retirarte o cambiar tu elección antes de la fecha límite de cambios que aparece en tu reserva."),
            ("¿Cómo invito a mi madre, padre o tutor?", "Ve a Acceso familiar, escribe su correo electrónico y elige lo que puede ver. Recibirá un correo con un enlace."),
            ("Hay información incorrecta en mi perfil. ¿Cómo la corrijo?", "Abre Mi perfil. Junto a la información de tu escuela, selecciona Solicitar una corrección y dinos qué está mal.")));
    }

    private static ContentBlock Block(string key, string page, string language, string title, string body) =>
        new() { Key = key, Page = page, Language = language, Title = title, BodyMarkdown = body };

    /// <summary>Questions and answers as Markdown: each question is a level-3 heading followed by its answer.</summary>
    private static string Faq(params (string Question, string Answer)[] items) =>
        string.Join("\n\n", items.Select(i => $"### {i.Question}\n\n{i.Answer}"));

    // ---------------------------------------------------------------- Claim acknowledgments and consents

    private static IEnumerable<AcknowledgmentTemplate> Acknowledgments() =>
    [
        new() { Code = AcknowledgmentCodes.EnrollIntent, Version = 3, SortOrder = 1, IsRequired = true,
            Text = "I understand that claiming my spot tells {{institution}} I plan to enroll for {{term}}." },
        new() { Code = AcknowledgmentCodes.OneClaim, Version = 1, SortOrder = 2, IsRequired = true,
            Text = "I can hold only one claimed spot at a time." },
        new() { Code = AcknowledgmentCodes.InfoAccurate, Version = 1, SortOrder = 3, IsRequired = true,
            Text = "The information in my profile is accurate." },
    ];

    private static IEnumerable<ConsentTemplate> Consents() =>
    [
        new() { Code = ConsentCodes.ShareWithInstitution, Version = 2, AppliesTo = ConsentParty.Student, Under18Only = false,
            Text = "I agree that DHE can share my Common Student Profile and my claim with {{institution}} so the college can prepare for my enrollment." },
        new() { Code = ConsentCodes.GuardianConsent, Version = 1, AppliesTo = ConsentParty.Guardian, Under18Only = true,
            Text = "As a parent or guardian of {{preferred_name}}, I agree that they can claim a spot at {{institution}} for {{term}}, and that DHE can share their profile with the college." },
    ];

    // ---------------------------------------------------------------- Email templates

    private static IEnumerable<EmailTemplate> EmailTemplates() =>
    [
        Email(EmailTemplateCodes.ClaimConfirmation, "Your spot at {{institution}} is claimed",
            "<p>Hi {{preferred_name}},</p>"
            + "<p>You claimed your spot at {{institution}} in {{program}}. Your claim number is {{claim_number}}.</p>"
            + "<p>We are sending your claim to the college now. <a href=\"{{portal_link}}\">See your claim and next steps</a>.</p>"),
        Email(EmailTemplateCodes.DeadlineReminder, "Claim your spot by {{deadline}}",
            "<p>Hi {{preferred_name}},</p>"
            + "<p>You have college offers waiting. Claim your spot by {{deadline}}.</p>"
            + "<p><a href=\"{{portal_link}}\">Review your offers</a></p>"),
        Email(EmailTemplateCodes.GuardianInvite, "{{preferred_name}} invited you to MyMassFuture",
            "<p>Hello,</p>"
            + "<p>{{preferred_name}} invited you to follow their college offers in MyMassFuture.</p>"
            + "<p><a href=\"{{portal_link}}\">Accept the invitation</a></p>"),
        Email(EmailTemplateCodes.DocumentReturned, "A document needs your attention",
            "<p>Hi {{preferred_name}},</p>"
            + "<p>A document you uploaded needs a change. Open your checklist to see what to do.</p>"
            + "<p><a href=\"{{portal_link}}\">Open your checklist</a></p>"),
        Email(EmailTemplateCodes.NewMessage, "You have a new message",
            "<p>Hi {{preferred_name}},</p>"
            + "<p>You have a new message in MyMassFuture.</p>"
            + "<p><a href=\"{{portal_link}}\">Read the message</a></p>"),
        Email(EmailTemplateCodes.NewOffer, "You have a new offer from {{institution}}",
            "<p>Hi {{preferred_name}},</p>"
            + "<p>{{institution}} has offered you a spot. Review it and compare it with your other offers.</p>"
            + "<p><a href=\"{{portal_link}}\">See your offer</a></p>"),
        Email(EmailTemplateCodes.VerifyEmail, "Confirm your email for MyMassFuture",
            "<p>Hi {{display_name}},</p>"
            + "<p>Confirm your email to finish creating your MyMassFuture account.</p>"
            + "<p><a href=\"{{action_link}}\">Confirm your email</a></p>"
            + "<p>If you did not create an account, you can ignore this email.</p>"),
        Email(EmailTemplateCodes.PasswordReset, "Reset your MyMassFuture password",
            "<p>Hi {{display_name}},</p>"
            + "<p>We received a request to reset your password.</p>"
            + "<p><a href=\"{{action_link}}\">Choose a new password</a></p>"
            + "<p>If you did not ask for this, you can ignore this email. Your password stays the same.</p>"),
    ];

    private static EmailTemplate Email(string code, string subject, string body) =>
        new() { Code = code, Language = English, Subject = subject, BodyHtml = body };

    // ---------------------------------------------------------------- Field policies (02-data-model.md section 2)

    private static IEnumerable<FieldPolicy> FieldPolicies()
    {
        // Sasid is shown masked; MiddleSchoolName is never displayed and the System fields are never shown as profile fields.
        FieldPolicy[] student =
        [
            Policy("Sasid", "Identity", "SASID", FromDese, help: "Your state student ID. We show only the last four digits."),
            Policy("FirstName", "Identity", "Legal first name", FromDese),
            Policy("MiddleName", "Identity", "Middle name", FromDese),
            Policy("LastName", "Identity", "Legal last name", FromDese),
            Policy("Suffix", "Identity", "Suffix", FromDese),
            Policy("PreferredName", "Identity", "Preferred name", YouAddedThis, editable: true, help: "The name we use to greet you."),
            Policy("DateOfBirth", "Identity", "Date of birth", FromDese),
            Policy("HighSchool", "School", "High school", FromDese),
            Policy("GraduationYear", "School", "Class of", FromDese),
            Policy("AddressLine1", "Contact", "Street address", FromDese, editable: true, review: true, help: "A change is checked by DHE before it is saved."),
            Policy("AddressLine2", "Contact", "Apartment or unit", FromDese, editable: true, review: true),
            Policy("City", "Contact", "City or town", FromDese, editable: true, review: true),
            Policy("State", "Contact", "State", FromDese, editable: true, review: true),
            Policy("PostalCode", "Contact", "ZIP code", FromDese, editable: true, review: true),
            Policy("Email", "Contact", "Email", FromAccount, editable: true),
            Policy("MobilePhone", "Contact", "Mobile phone", YouAddedThis, editable: true),
            Policy("SmsOptIn", "Contact", "Text message reminders", YouAddedThis, editable: true, help: "Message and data rates may apply."),
            Policy("PreferredLanguage", "Contact", "Preferred language", YouAddedThis, editable: true),
        ];

        FieldPolicy[] preference =
        [
            Policy("Priority1Code", "Preferences", "Top priority", YouAddedThis, editable: true),
            Policy("Priority2Code", "Preferences", "Second priority", YouAddedThis, editable: true),
            Policy("Priority3Code", "Preferences", "Third priority", YouAddedThis, editable: true),
            Policy("InterestAreas", "Preferences", "Areas of interest", YouAddedThis, editable: true),
            Policy("HousingInterest", "Preferences", "Housing", YouAddedThis, editable: true),
        ];

        FieldPolicy[] guardian =
        [
            Policy("FirstName", "Contact", "First name", FromAccount, editable: true),
            Policy("LastName", "Contact", "Last name", FromAccount, editable: true),
            Policy("Email", "Contact", "Email", FromAccount),
            Policy("MobilePhone", "Contact", "Mobile phone", YouAddedThis, editable: true),
        ];

        return Numbered(nameof(Student), student)
            .Concat(Numbered(nameof(StudentPreference), preference))
            .Concat(Numbered(nameof(Guardian), guardian));
    }

    private static FieldPolicy Policy(string field, string section, string label, string source, bool editable = false, bool review = false, string? help = null) =>
        new() { FieldName = field, Section = section, DisplayLabel = label, SourceLabel = source, StudentEditable = editable, RequiresDheReview = review, HelpText = help };

    private static IEnumerable<FieldPolicy> Numbered(string entityName, FieldPolicy[] policies)
    {
        for (var i = 0; i < policies.Length; i++)
        {
            policies[i].EntityName = entityName;
            policies[i].SortOrder = i + 1;
            yield return policies[i];
        }
    }

    // ---------------------------------------------------------------- Identity questions (02-data-model.md section 3)

    private static IEnumerable<IdentityQuestion> IdentityQuestions() =>
    [
        new() { Code = IdentityQuestionCodes.HighSchool, Prompt = "Which high school do you attend?", SourceField = "HighSchool", IsSchoolHistory = true, DistractorRule = "SameDistrictHighSchools" },
        new() { Code = IdentityQuestionCodes.MiddleSchool, Prompt = "Which middle school did you attend?", SourceField = "MiddleSchoolName", IsSchoolHistory = true, DistractorRule = "NearbyMiddleSchools" },
        new() { Code = IdentityQuestionCodes.GraduationYear, Prompt = "What year do you finish high school?", SourceField = "GraduationYear", IsSchoolHistory = true, DistractorRule = "AdjacentYears" },
        new() { Code = IdentityQuestionCodes.Street, Prompt = "Which street do you live on?", SourceField = "AddressLine1", IsSchoolHistory = false, DistractorRule = "SameCityStreets" },
        new() { Code = IdentityQuestionCodes.City, Prompt = "Which city or town do you live in?", SourceField = "City", IsSchoolHistory = false, DistractorRule = "NearbyCities" },
        new() { Code = IdentityQuestionCodes.PhoneLast4, Prompt = "What are the last four digits of your mobile phone number?", SourceField = "MobilePhone", IsSchoolHistory = false, DistractorRule = "RandomDigits" },
    ];

    // ---------------------------------------------------------------- Task templates (03-business-rules.md section 7)

    /// <summary>The template every document request's checklist task hangs on; the task takes the request's own title and due date.</summary>
    public const string DocumentRequestTaskCode = "DOCUMENT_REQUEST";

    private static IEnumerable<TaskTemplate> TaskTemplates()
    {
        TaskTemplate[] templates =
        [
            Task("REVIEW_OFFERS", "Review your offers", "See every college that offered you a spot.", TaskStage.ReviewOffers, TaskCondition.HasOffers),
            Task("COMPARE_TOP_CHOICES", "Compare your top choices", "Put up to three offers side by side.", TaskStage.ReviewOffers, TaskCondition.HasOffers),
            Task("MAKE_COST_PLAN", "Make a cost plan", "Use the Cost Planner to see how you could pay for college. Figures are estimates.", TaskStage.ReviewOffers, TaskCondition.HasOffers),
            Task("INVITE_GUARDIAN", "Invite a parent or guardian", "A parent or guardian needs to give consent before you can claim a spot.", TaskStage.Claim, TaskCondition.Under18),
            Task("CLAIM_SPOT", "Claim your spot", "Choose one college and claim your spot before the deadline.", TaskStage.Claim, TaskCondition.NoActiveClaim,
                DueRule.DaysBeforeClaimDeadline, 0, CompletionMode.System, nameof(ClaimEventType.ClaimSubmitted)),
            Task("WELCOME_EMAIL", "Watch for your welcome email from {{institution}}", "The college sends your next steps by email.", TaskStage.AfterClaim, TaskCondition.ClaimSubmitted),
            Task("FINAL_TRANSCRIPT", "Submit your final transcript to {{institution}}", "Ask your high school to send your final transcript after graduation.", TaskStage.GetReady, TaskCondition.ClaimSubmitted,
                DueRule.DaysBeforeTermStart, 30),
            Task("APPLY_HOUSING", "Apply for housing at {{institution}}", "Follow the college's steps to apply for a room on campus.", TaskStage.GetReady, TaskCondition.HousingOnCampus),
            Task("FAFSA_MASFA", "Complete the FAFSA or MASFA", "These forms are how colleges decide on financial aid.", TaskStage.GetReady, TaskCondition.Always),
            Task(DocumentRequestTaskCode, "Send the document you were asked for", "A college or DHE asked you for a document.", TaskStage.AfterClaim, TaskCondition.OpenDocumentRequest,
                DueRule.None, null, CompletionMode.System),
            Task("ORIENTATION", "Sign up for orientation at {{institution}}", "Orientation helps you get ready for your first semester.", TaskStage.GetReady, TaskCondition.ClaimSubmitted,
                DueRule.DaysBeforeTermStart, 14),
        ];

        for (var i = 0; i < templates.Length; i++)
        {
            templates[i].SortOrder = i + 1;
        }

        return templates;
    }

    private static TaskTemplate Task(
        string code,
        string title,
        string description,
        TaskStage stage,
        TaskCondition appliesWhen,
        DueRule dueRule = DueRule.None,
        int? dueDays = null,
        CompletionMode completionMode = CompletionMode.Student,
        string? systemEventCode = null) =>
        new()
        {
            Code = code,
            Title = title,
            Description = description,
            Stage = stage,
            AppliesWhen = appliesWhen,
            DueRule = dueRule,
            DueDays = dueDays,
            CompletionMode = completionMode,
            SystemEventCode = systemEventCode,
        };
}
