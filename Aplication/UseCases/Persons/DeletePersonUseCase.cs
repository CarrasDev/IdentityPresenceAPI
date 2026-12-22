using Application.Exceptions;
using Domain;
using Domain.Abstractions;
using System;
using System.Collections.Generic;
using System.Text;

namespace Application.UseCases.Persons
{
    public class DeletePersonUseCase
    {

        private readonly IRepository<PersonEntity, Guid> _repository;

        public DeletePersonUseCase(IRepository<PersonEntity, Guid> repository)
        {
            _repository = repository;
        }

        public async Task ExecuteAsync(Guid id)
        {
            var person = await _repository.GetByIdAsync(id);

            if (person == null)
            {
                throw new ResourceNotFoundException("person.not_found", "No se encontró la persona.");
            }

            await _repository.DeleteAsync(person);
            await _repository.SaveChangesAsync();
        }
    }
}
