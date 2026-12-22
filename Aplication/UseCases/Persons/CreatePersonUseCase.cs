using Application.DTOs.Person;
using Application.Exceptions;
using Domain;
using Domain.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace Application.UseCases.Persons
{
    public class CreatePersonUseCase
    {
        private readonly IRepository<PersonEntity, Guid> _repository;
        private readonly ICodeRepository<PersonEntity> _codeRepository;


        public CreatePersonUseCase(IRepository<PersonEntity, Guid> repository, ICodeRepository<PersonEntity> codeRepository)
        {
            _repository = repository;
            _codeRepository = codeRepository;
        }

        public async Task<PersonEntity> ExecuteAsync(CreatePersonDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Code))
            {
                throw new RequestValidationException("person.invalid_data", "Los datos de la persona no son válidos.");
            }

            if (await _codeRepository.ExistsWithCodeAsync(dto.Code))
            {
                throw new ConflictException("person.code_conflict", "El código ya está en uso.");
            }

            PersonEntity person;
            try
            {
                person = new PersonEntity(dto.Code, dto.FirstName, dto.LastName, dto.Email, dto.PhoneNumber);
            }
            catch (ArgumentException ex) when (ex.GetType() == typeof(ArgumentException) &&
                ex.ParamName is "code" or "firstName" or "lastName" or "email" or "phoneNumber")
            {
                throw new RequestValidationException("person.invalid_data", "Los datos de la persona no son válidos.", ex);
            }

            await _repository.AddAsync(person);
            await _repository.SaveChangesAsync();

            return person;
        }
    }
}
