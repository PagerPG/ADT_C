
// Example usage
var bankAccountId = BankAccountId.New();
var client = new Client("John Doe");

BankAccount state = new BankAccount.NewAccount();

var commands = new BankAccountCommand[]
{
    new OpenBankAccount(bankAccountId, client, (Money)0m, DateTime.Now),
    new Deposit(bankAccountId, (Money)100m),
    new Withdraw(bankAccountId, (Money)100m),
    new CloseBankAccount(bankAccountId, DateTime.Now)
};

foreach (var cmd in commands)
{
    var res = state.Execute(cmd);
    if (!res.IsOk)
    {
        Console.WriteLine($"Error: {res.Error}");
        continue;
    }

    foreach (var ev in res.Success)
    {
        state = state.Apply(ev);
    }
}

Console.WriteLine($"Final state: {state}");


// Domain types
public readonly record struct Money
{
    public decimal Value { get; }
    public Money(decimal value) => Value = value;
    public static implicit operator Money(decimal d) => new Money(d);
    public static Money operator +(Money a, Money b) => new Money(a.Value + b.Value);
    public static Money operator -(Money a, Money b) => new Money(a.Value - b.Value);
}

public sealed record Client(string Name);

public readonly struct BankAccountId
{
    public Guid Id { get; }
    public BankAccountId(Guid id) => Id = id;
    public static BankAccountId New() => new BankAccountId(Guid.NewGuid());
    public override string ToString() => Id.ToString();
}

// Commands
public abstract record BankAccountCommand;

public record OpenBankAccount(BankAccountId Id, Client Client, Money Balance, DateTime OpenDate): BankAccountCommand;
public record CloseBankAccount(BankAccountId Id, DateTime CloseDate) : BankAccountCommand;
public record Deposit(BankAccountId Id, Money Amount) : BankAccountCommand;
public record Withdraw(BankAccountId Id, Money Amount) : BankAccountCommand;

// Events
public abstract record BankAccountEvent;
public record BankAccountOpened(BankAccountId Id, Client Client, Money Balance, DateTime OpenDate) : BankAccountEvent;
public record BankAccountClosed(BankAccountId Id, DateTime CloseDate) : BankAccountEvent;
public record MoneyDeposited(BankAccountId Id, Money Amount) : BankAccountEvent;
public record MoneyWithdrawn(BankAccountId Id, Money Amount) : BankAccountEvent;

// Errors
public enum BankAccountError
{
    AlreadyOpened,
    AccountClosed,
    BankAccountNotOpen,
    InsufficientBalance,
    InvalidCommand
}

// Aggregate state (immutable)
public abstract record BankAccount(BankAccountId? Id = null)
{
    //States
    public record NewAccount(BankAccountId? Id = null) : BankAccount(Id);
    public record OpenedAccount(BankAccountId? Id, Client Client, Money Balance, DateTime OpenDate): BankAccount(Id);
    public record ClosedAccount(BankAccountId? Id, Client Client, Money Balance, DateTime OpenDate, DateTime CloseDate) : BankAccount(Id);

    // Command handling
    public Result<List<BankAccountEvent>, BankAccountError> Execute(BankAccountCommand command)
    {
        return (this, command) switch
        {
            (NewAccount _, OpenBankAccount ob) => new Ok([ new BankAccountOpened(ob.Id, ob.Client, ob.Balance, ob.OpenDate) ]),

            (NewAccount _, CloseBankAccount or Deposit or Withdraw _) => new Err(BankAccountError.BankAccountNotOpen),
            (OpenedAccount _, OpenBankAccount _) => new Err(BankAccountError.AlreadyOpened),

            (OpenedAccount opened, Deposit dep) => new Ok([ new MoneyDeposited(opened.Id.Value, dep.Amount) ]),
            (OpenedAccount opened, Withdraw w) => opened.Balance.Value >= w.Amount.Value
                ? new Ok([ new MoneyWithdrawn(opened.Id.Value, w.Amount) ])
                : new Err(BankAccountError.InsufficientBalance),

            (OpenedAccount opened, CloseBankAccount cb)  => new Ok([ new BankAccountClosed(opened.Id.Value, cb.CloseDate) ]),

            (ClosedAccount _, OpenBankAccount _) => new Err(BankAccountError.AccountClosed),
            (ClosedAccount _, CloseBankAccount or Deposit or Withdraw _) => new Err(BankAccountError.AccountClosed),
            _ => new Err(BankAccountError.InvalidCommand)
        };
    }

    // Event application
    public BankAccount Apply(BankAccountEvent ev)
    {
        return (this, ev) switch
        {
            (NewAccount _, BankAccountOpened opened) => new OpenedAccount(opened.Id, opened.Client, opened.Balance, opened.OpenDate),
            (OpenedAccount opened, BankAccountClosed closed) => new ClosedAccount(opened.Id, opened.Client, opened.Balance, opened.OpenDate, closed.CloseDate),
            (OpenedAccount opened, MoneyDeposited dep) => new OpenedAccount(opened.Id, opened.Client, opened.Balance + dep.Amount, opened.OpenDate),
            (OpenedAccount opened, MoneyWithdrawn w) => new OpenedAccount(opened.Id, opened.Client, opened.Balance - w.Amount, opened.OpenDate),
            // Any other event/state combos are no-ops and return current state
            _ => this
        };
    }
}

// Helpers types
public class Result<TSuccess, TError>
{
    public bool IsOk { get; }
    public TSuccess Success { get; }
    public TError Error { get; }

    protected Result(TSuccess s)
    {
        IsOk = true;
        Success = s;
        Error = default!;
    }

    protected Result(TError e)
    {
        IsOk = false;
        Success = default!;
        Error = e;
    }

    public static Result<TSuccess, TError> Ok(TSuccess s) => new(s);
    public static Result<TSuccess, TError> Err(TError e) => new(e);
    
    public static implicit operator Result<TSuccess, TError>(TSuccess s) => Ok(s);
    public static implicit operator Result<TSuccess, TError>(TError e) => Err(e);
}

public class Ok(List<BankAccountEvent> s) : Result<List<BankAccountEvent>, BankAccountError>(s);

public class Err(BankAccountError s) : Result<List<BankAccountEvent>, BankAccountError>(s);