using Domain;
using Domain.Abstractions;

namespace Application.UseCases.Visits
{
    public class GetVisitByIdUseCase
    {
        private readonly IRepository<VisitEntity, Guid> _repository;

        public GetVisitByIdUseCase(IRepository<VisitEntity, Guid> repository)
        {
            _repository = repository;
        }

        public Task<VisitEntity?> ExecuteAsync(Guid id)
        {
            return _repository.GetByIdAsync(id);
        }
    }
}
