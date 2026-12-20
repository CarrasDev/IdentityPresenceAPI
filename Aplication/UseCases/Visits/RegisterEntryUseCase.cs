using Application.DTOs.Visits;
using Application.Exceptions;
using Domain;
using Domain.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace Application.UseCases.Visits
{
    public class RegisterEntryUseCase
    {
        private readonly IRepository<VisitEntity, Guid> _repository;
        private readonly IVisitRepository<VisitEntity> _visitRepository;
        private readonly ICodeRepository<PersonEntity> _personRepository;
        private readonly IRepository<PersonEntity, Guid> _persons;

        public RegisterEntryUseCase(
            IRepository<VisitEntity, Guid> repository,
            IVisitRepository<VisitEntity> visitRepository,
            ICodeRepository<PersonEntity> personRepository,
            IRepository<PersonEntity, Guid> persons)
        {
            _repository = repository;
            _visitRepository = visitRepository;
            _personRepository = personRepository;
            _persons = persons;
        }

        public async Task<RegisterEntryResult> ExecuteAsync(RegisterEntryDto dto)
        {
            PersonEntity person;
            VisitEntity visit;

            if (dto.PersonId.HasValue)
            {
                visit = DomainValidation.Execute(() => new VisitEntity(dto.PersonId.Value, dto.EntryTime));
                person = await _persons.GetByIdAsync(visit.PersonId)
                    ?? throw new ResourceNotFoundException("No se encontró la persona de la visita.");
            }
            else if (!string.IsNullOrWhiteSpace(dto.Code))
            {
                person = await _personRepository.GetByCodeAsync(dto.Code)
                    ?? throw new ResourceNotFoundException("No se encontró la persona de la visita.");
                visit = DomainValidation.Execute(() => new VisitEntity(person.Id, dto.EntryTime));
            }
            else
            {
                throw new RequestValidationException("Se debe proporcionar un PersonId o un Code para registrar la entrada.");
            }

            if (await _visitRepository.HasActiveVisitAsync(person.Id))
            {
                throw new ConflictException("Esta persona ya tiene una visita activa.");
            }

            await _repository.AddAsync(visit);
            await _repository.SaveChangesAsync();

            return new RegisterEntryResult(visit, person);
        }

    }
}
