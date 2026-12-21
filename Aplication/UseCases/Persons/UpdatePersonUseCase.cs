using Application.DTOs.Person;
using Application.Exceptions;
using Domain;
using Domain.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace Application.UseCases.Persons
{
    public class UpdatePersonUseCase
    {
        private readonly IRepository<PersonEntity, Guid> _repository;

        public UpdatePersonUseCase(IRepository<PersonEntity, Guid> repository)
        {
            _repository = repository;
        }

        public async Task<PersonEntity> ExecuteAsync(UpdatePersonDto dto)
        {
            var person = await _repository.GetByIdAsync(dto.Id);

            if (person == null)
            {
                throw new ResourceNotFoundException("person.not_found", "No se encontró la persona.");
            }

            try
            {
                person.UpdatePersonalInfo(dto.FirstName, dto.LastName, dto.Email, dto.PhoneNumber);
            }
            catch (ArgumentException ex) when (ex.GetType() == typeof(ArgumentException) &&
                ex.ParamName is "firstName" or "lastName" or "email" or "phoneNumber")
            {
                throw new RequestValidationException("person.invalid_data", "Los datos de la persona no son válidos.", ex);
            }

            await _repository.UpdateAsync(person);
            await _repository.SaveChangesAsync();

            return person;
        }
    }
}
