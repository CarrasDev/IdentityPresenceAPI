using Application.DTOs.Visits;
using Application.Exceptions;
using Domain;
using Domain.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace Application.UseCases.Visits
{
    public class RegisterExitUseCase
    {
        private readonly IRepository<VisitEntity, Guid> _repository;
        private readonly IVisitRepository<VisitEntity> _visitRepository;


        public RegisterExitUseCase(
            IRepository<VisitEntity, Guid> repository,
            IVisitRepository<VisitEntity> visitRepository)
        {
            _repository = repository;
            _visitRepository = visitRepository;
        }

        public async Task<VisitEntity> ExecuteAsync(RegisterExitDto dto)
        {
            VisitEntity? visit;

            if (dto.VisitId.HasValue)
            {
                visit = await _repository.GetByIdAsync(dto.VisitId.Value);

                if (visit == null)
                {
                    throw new ResourceNotFoundException("visit.not_found", "No se encontró la visita.");
                }
            }
            else if (!string.IsNullOrWhiteSpace(dto.Code))
            {
                visit = await _visitRepository.GetActiveVisitByPersonCodeAsync(dto.Code);

                if (visit == null)
                {
                    throw new ResourceNotFoundException("visit.not_found", "No se encontró la visita.");
                }
            }
            else
            {
                throw new RequestValidationException("visit.invalid_identifier", "Debe proporcionarse un identificador válido.");
            }

            if (!visit.isActive)
            {
                throw new ConflictException("visit.already_closed", "La salida ya está registrada.");
            }

            try
            {
                visit.RegisterExit(dto.ExitTime);
            }
            catch (ArgumentException ex) when (ex.GetType() == typeof(ArgumentException) && ex.ParamName == "exitTime")
            {
                throw new RequestValidationException("visit.invalid_exit_time", "La salida debe ser posterior a la entrada.", ex);
            }

            await _repository.UpdateAsync(visit);
            await _repository.SaveChangesAsync();

            return visit;
        }
    }
}
