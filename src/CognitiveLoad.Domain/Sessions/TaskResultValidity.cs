namespace CognitiveLoad.Domain.Sessions;

// Відсутність оцінки не означає невдачу: очікування, виконання та припинення проходження мають окремі стани.
public enum TaskResultValidity : short
{
	Success = 1,
	IncorrectResult = 2
}
