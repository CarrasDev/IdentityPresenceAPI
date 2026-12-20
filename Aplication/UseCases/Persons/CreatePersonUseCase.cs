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
            var person = DomainValidation.Execute(() => new PersonEntity(dto.Code, dto.FirstName, dto.LastName, dto.Email, dto.PhoneNumber));

            if (await _codeRepository.ExistsWithCodeAsync(person.Code))
            {
                throw new ConflictException("El código ya existe en el sistema");
            }

            await _repository.AddAsync(person);
            await _repository.SaveChangesAsync();

            return person;
        }
    }
}
