using Application.Exceptions;
using Domain;
using Domain.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace Application.UseCases.Persons
{
    public class GetPersonByCodeUseCase
    {
        private readonly ICodeRepository<PersonEntity> _codeRepository;

        public GetPersonByCodeUseCase(ICodeRepository<PersonEntity> codeRepository)
        {
            _codeRepository = codeRepository;
        }

        public async Task<PersonEntity> ExecuteAsync(string code)
        {
            if (string.IsNullOrWhiteSpace(code))
            {
                throw new RequestValidationException("person.invalid_data", "Los datos de la persona no son válidos.");
            }

            var person = await _codeRepository.GetByCodeAsync(code);

            if (person == null)
            {
                throw new ResourceNotFoundException("person.not_found", "No se encontró la persona.");
            }

            return person;
        }
    }
}
