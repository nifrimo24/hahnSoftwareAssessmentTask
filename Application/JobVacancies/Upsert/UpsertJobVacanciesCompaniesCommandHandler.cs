using Application.Companies.Create;
using Application.Companies.Update;
using Application.JobVacancies.Common.Requests;
using Application.JobVacancies.Common.Responses;
using Application.JobVacancies.Create;
using Application.JobVacancies.Update;
using Domain.Companies;
using Domain.JobVacancies;
using MediatR;

namespace Application.JobVacancies.Upsert;

/// <summary>
/// Orchestrates the bulk upsert (create-or-update) workflow for companies and their associated
/// job vacancies. This is the central handler invoked by the <c>POST /upsert</c> endpoint and
/// is the main entry point used by the Worker Service to synchronize external job data into the system.
///
/// <para><b>Processing flow for each record in the batch:</b></para>
/// <list type="number">
///   <item>Looks up the company by <c>CompanyName</c> in the repository.</item>
///   <item>If the company exists → delegates to <see cref="HandleExistingCompany"/> which updates
///         the company data and then checks whether the job vacancy already exists by <c>ApiId</c>.</item>
///   <item>If the company does not exist → delegates to <see cref="HandleNewCompany"/> which creates
///         the company first, then re-enters the existing-company flow to handle the vacancy.</item>
///   <item>For the job vacancy: if it exists by <c>ApiId</c> → updates it; otherwise → creates it.</item>
/// </list>
///
/// <para><b>Design decisions:</b></para>
/// <list type="bullet">
///   <item>Uses <see cref="ISender"/> (MediatR) internally to dispatch individual Create/Update
///         commands, keeping each sub-operation in its own handler with a single responsibility.</item>
///   <item>Idempotency relies on <c>CompanyName</c> for companies and <c>ApiId</c> for job vacancies.</item>
///   <item>Records are processed sequentially to avoid concurrency conflicts in the EF Core
///         Change Tracker within a single <c>SaveChangesAsync</c> scope.</item>
/// </list>
/// </summary>
internal class UpsertJobVacanciesCompaniesCommandHandler : IRequestHandler<UpsertJobVacanciesCompaniesCommand, List<UpsertJobVacancyCompanyResponse>>
{
    private readonly ICompanyRepository _companyRepository;
    private readonly IJobVacancyRepository _jobVacancyRepository;
    private readonly ISender _mediator;

    /// <summary>
    /// Initializes a new instance of the <see cref="UpsertJobVacanciesCompaniesCommandHandler"/> class.
    /// </summary>
    /// <param name="companyRepository">Repository for querying companies by name.</param>
    /// <param name="jobVacancyRepository">Repository for querying job vacancies by external API identifier.</param>
    /// <param name="mediator">MediatR sender used to dispatch individual Create/Update commands.</param>
    /// <exception cref="ArgumentNullException">Thrown when any dependency is <c>null</c>.</exception>
    public UpsertJobVacanciesCompaniesCommandHandler(ICompanyRepository companyRepository, IJobVacancyRepository jobVacancyRepository, ISender mediator)
    {
        _companyRepository = companyRepository ?? throw new ArgumentNullException(nameof(companyRepository));
        _jobVacancyRepository = jobVacancyRepository ?? throw new ArgumentNullException(nameof(jobVacancyRepository));
        _mediator = mediator ?? throw new ArgumentNullException(nameof(mediator));
    }

    /// <summary>
    /// Processes a batch of job-vacancy-and-company pairs, creating or updating each one as needed.
    /// Iterates sequentially through <paramref name="command"/>.<see cref="UpsertJobVacanciesCompaniesCommand.JobVacancyCompanies"/>
    /// and builds a response list that maps each processed record to its resulting company and vacancy IDs.
    /// </summary>
    /// <param name="command">The command containing the list of <see cref="JobVacancyCompanyRequest"/> items to upsert.</param>
    /// <param name="cancellationToken">Token to observe for cancellation requests.</param>
    /// <returns>
    /// A list of <see cref="UpsertJobVacancyCompanyResponse"/> where each entry contains the company ID,
    /// job vacancy ID, and a 1-based register number indicating its position in the batch.
    /// </returns>
    public async Task<List<UpsertJobVacancyCompanyResponse>> Handle(UpsertJobVacanciesCompaniesCommand command,
        CancellationToken cancellationToken)
    {
        var registerNumber = 1;
        var responses = new List<UpsertJobVacancyCompanyResponse>();

        foreach (var request in command.JobVacancyCompanies)
        {
            var existingCompany = await _companyRepository.GetByCompanyNameAsync(request.CompanyName);

            var response = existingCompany != null
                ? await HandleExistingCompany(request, existingCompany.Id, registerNumber, cancellationToken)
                : await HandleNewCompany(request, registerNumber, cancellationToken);

            responses.Add(response);
            registerNumber++;
        }

        return responses;
    }

    /// <summary>
    /// Handles the upsert flow when the company already exists in the database.
    /// First updates the company's mutable fields (logo, geo-location, industry),
    /// then checks if a job vacancy with the same <c>ApiId</c> already exists:
    /// <list type="bullet">
    ///   <item>If the vacancy exists → updates it via <see cref="HandleUpdateJobVacancy"/>.</item>
    ///   <item>If the vacancy does not exist → creates it via <see cref="HandleCreateJobVacancy"/>.</item>
    /// </list>
    /// </summary>
    /// <param name="request">The incoming data containing both company and job vacancy fields.</param>
    /// <param name="existingCompanyId">The database ID of the already-existing company.</param>
    /// <param name="registerNumber">The 1-based position of this record in the batch (used in the response).</param>
    /// <param name="cancellationToken">Token to observe for cancellation requests.</param>
    /// <returns>A response containing the updated company ID, the created/updated vacancy ID, and the register number.</returns>
    private async Task<UpsertJobVacancyCompanyResponse> HandleExistingCompany(JobVacancyCompanyRequest request, int existingCompanyId, int registerNumber, CancellationToken cancellationToken)
    {
        var updatedCompanyId = await HandleUpdateCompany(request, existingCompanyId, cancellationToken);
        
        var existingJobVacancy = await _jobVacancyRepository.GetByIApiIdAsync(request.ApiId);

        var jobVacancyId = existingJobVacancy != null
            ? await HandleUpdateJobVacancy(request, existingJobVacancy.Id, cancellationToken)
            : await HandleCreateJobVacancy(request, existingCompanyId, cancellationToken);
        
        return new UpsertJobVacancyCompanyResponse(updatedCompanyId, jobVacancyId, registerNumber);
    }

    /// <summary>
    /// Handles the upsert flow when the company does not yet exist in the database.
    /// Creates the company first by dispatching a <see cref="CreateCompanyCommand"/> via MediatR,
    /// then delegates to <see cref="HandleExistingCompany"/> with the newly created company ID
    /// to handle the job vacancy create-or-update logic.
    /// </summary>
    /// <param name="request">The incoming data containing both company and job vacancy fields.</param>
    /// <param name="registerNumber">The 1-based position of this record in the batch (used in the response).</param>
    /// <param name="cancellationToken">Token to observe for cancellation requests.</param>
    /// <returns>A response containing the new company ID, the created/updated vacancy ID, and the register number.</returns>
    private async Task<UpsertJobVacancyCompanyResponse> HandleNewCompany(JobVacancyCompanyRequest request, int registerNumber, CancellationToken cancellationToken)
    {
        var companyCommand = new CreateCompanyCommand(
            request.CompanyName,
            request.CompanyLogo,
            request.GeoLocation,
            request.Industry
        );

        var newCompanyId = await _mediator.Send(companyCommand, cancellationToken);

        return await HandleExistingCompany(request, newCompanyId, registerNumber, cancellationToken);
    }
    
    /// <summary>
    /// Updates an existing company's mutable fields (logo, geo-location, industry) by dispatching
    /// an <see cref="UpdateCompanyCommand"/> via MediatR. The company name is not updated because
    /// it serves as the natural key for idempotent lookups.
    /// </summary>
    /// <param name="request">The incoming data containing the updated company fields.</param>
    /// <param name="existingId">The database ID of the company to update.</param>
    /// <param name="cancellationToken">Token to observe for cancellation requests.</param>
    /// <returns>The ID of the updated company.</returns>
    private async Task<int> HandleUpdateCompany(JobVacancyCompanyRequest request, int existingId, CancellationToken cancellationToken )
    {
        var updateCompanyCommand = new UpdateCompanyCommand(
            existingId,
            request.CompanyLogo,
            request.GeoLocation,
            request.Industry
        );
        
        return await _mediator.Send(updateCompanyCommand, cancellationToken);
    }

    /// <summary>
    /// Creates a new job vacancy linked to an existing company by dispatching a
    /// <see cref="CreateJobVacancyCommand"/> via MediatR. All vacancy fields from the external
    /// API (title, description, salary range, type, level, etc.) are mapped into the command.
    /// </summary>
    /// <param name="request">The incoming data containing the job vacancy fields from the external API.</param>
    /// <param name="existingId">The database ID of the company this vacancy belongs to.</param>
    /// <param name="cancellationToken">Token to observe for cancellation requests.</param>
    /// <returns>The ID of the newly created job vacancy.</returns>
    private async Task<int> HandleCreateJobVacancy(JobVacancyCompanyRequest request, int existingId, CancellationToken cancellationToken )
    {
        var createJobVacancyCommand = new CreateJobVacancyCommand(
            existingId,
            request.ApiId,
            request.AnnualSalaryMax,
            request.AnnualSalaryMin,
            request.CreatedAt,
            request.Currency,
            request.Description,
            request.Excerpt,
            request.Level,
            request.PostedDate,
            request.Title,
            request.Type,
            request.Url
        );
        
        return await _mediator.Send(createJobVacancyCommand, cancellationToken);
    }
    
    /// <summary>
    /// Updates an existing job vacancy's fields by dispatching an <see cref="UpdateJobVacancyCommand"/>
    /// via MediatR. The vacancy is identified by its database ID (previously looked up by <c>ApiId</c>).
    /// All mutable fields (salary, description, title, level, type, etc.) are overwritten with
    /// the latest data from the external API.
    /// </summary>
    /// <param name="request">The incoming data containing the updated job vacancy fields.</param>
    /// <param name="existingId">The database ID of the job vacancy to update.</param>
    /// <param name="cancellationToken">Token to observe for cancellation requests.</param>
    /// <returns>The ID of the updated job vacancy.</returns>
    private async Task<int> HandleUpdateJobVacancy(JobVacancyCompanyRequest request, int existingId, CancellationToken cancellationToken )
    {
        var updateJobVacancyCommand = new UpdateJobVacancyCommand(
            existingId,
            request.AnnualSalaryMax,
            request.AnnualSalaryMin,
            request.CreatedAt,
            request.Currency,
            request.Description,
            request.Excerpt,
            request.Level,
            request.PostedDate,
            request.Title,
            request.Type,
            request.Url
        );
        
        return await _mediator.Send(updateJobVacancyCommand, cancellationToken);
    }
}