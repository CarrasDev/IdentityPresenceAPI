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

        public RegisterEntryUseCase(
            IRepository<VisitEntity, Guid> repository,
            IVisitRepository<VisitEntity> visitRepository,
            ICodeRepository<PersonEntity> personRepository)
        {
            _repository = repository;
            _visitRepository = visitRepository;
            _personRepository = personRepository;
        }

        public async Task<VisitEntity> ExecuteAsync(RegisterEntryDto dto)
        {
            Guid personId;

            if (dto.PersonId.HasValue)
            {
                personId = dto.PersonId.Value;
            }
            else if (!string.IsNullOrWhiteSpace(dto.Code))
            {
                var person = await _personRepository.GetByCodeAsync(dto.Code);
                if (person == null)
                {
                    throw new ResourceNotFoundException("person.not_found", "No se encontró la persona.");
                }

                personId = person.Id;
            }
            else
            {
                throw new RequestValidationException("visit.invalid_identifier", "Debe proporcionarse un identificador válido.");
            }

            if (await _visitRepository.HasActiveVisitAsync(personId))
            {
                throw new ConflictException("visit.already_active", "La persona ya tiene una visita activa.");
            }

            VisitEntity visit;
            try
            {
                visit = new VisitEntity(personId, dto.EntryTime);
            }
            catch (ArgumentException ex) when (ex.GetType() == typeof(ArgumentException) && ex.ParamName == "personId")
            {
                throw new RequestValidationException("visit.invalid_identifier", "Debe proporcionarse un identificador válido.", ex);
            }

            await _repository.AddAsync(visit);
            await _repository.SaveChangesAsync();

            return await _repository.GetByIdAsync(visit.Id) ??
                throw new InvalidOperationException("Error al recuperar la visita creada");


        }

    }
}
