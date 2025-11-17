
// Example usage
var bankAccountId = BankAccountId.New();
var client = new Client("John Doe");

BankAccount state = new BankAccount();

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

public enum BankAccountState
{
    New,
    Opened,
    Closed
}

// Aggregate state (immutable)
public record BankAccount
{
    public BankAccount()
    {
        State = BankAccountState.New;
    }
    public BankAccount(BankAccountId? id, Client client, Money balance, DateTime openDate, DateTime? closeDate = null)
    {
        Id = id;
        State = closeDate is not null ? BankAccountState.Closed : BankAccountState.Opened;
        Client = client;
        Balance = balance;
        OpenDate = openDate;
        CloseDate = closeDate;
    }

    public BankAccountState State { get; set; }
    public BankAccountId? Id { get; set; }
    public Client? Client { get; set; }
    public Money? Balance { get; set; }
    public DateTime? OpenDate { get; set; }
    public DateTime? CloseDate { get; set; }
    
    public Result<List<BankAccountEvent>, BankAccountError> Execute(BankAccountCommand command)
    {
        return (this, command) switch
        {
            ({ State: BankAccountState.New}, OpenBankAccount ob) => new Ok([ new BankAccountOpened(ob.Id, ob.Client, ob.Balance, ob.OpenDate) ]),

            ({ State: BankAccountState.New}, CloseBankAccount or Deposit or Withdraw _) => new Err(BankAccountError.BankAccountNotOpen),
            
            ({ State: BankAccountState.Opened}, OpenBankAccount _) => new Err(BankAccountError.AlreadyOpened),

            ({ State: BankAccountState.Opened} opened, Deposit dep) => new Ok([ new MoneyDeposited(opened.Id.Value, dep.Amount) ]),
            ({ State: BankAccountState.Opened} opened, Withdraw w) => opened.Balance.Value.Value >= w.Amount.Value
                ? new Ok([ new MoneyWithdrawn(opened.Id.Value, w.Amount) ])
                : new Err(BankAccountError.InsufficientBalance),

            ({ State: BankAccountState.Opened} opened, CloseBankAccount cb)  => new Ok([ new BankAccountClosed(opened.Id.Value, cb.CloseDate) ]),

            ({ State: BankAccountState.Closed} _, OpenBankAccount _) => new Err(BankAccountError.AccountClosed),
            ({ State: BankAccountState.Closed} _, CloseBankAccount or Deposit or Withdraw _) => new Err(BankAccountError.AccountClosed),
            _ => new Err(BankAccountError.InvalidCommand)
        };
    }

    // Event application
    public BankAccount Apply(BankAccountEvent ev)
    {
        return (this, ev) switch
        {
            ({ State: BankAccountState.New} _, BankAccountOpened opened) => new BankAccount(opened.Id, opened.Client, opened.Balance, opened.OpenDate),
            ({ State: BankAccountState.Opened} opened, BankAccountClosed closed) => new BankAccount(opened.Id, opened.Client, opened.Balance.Value, opened.OpenDate.Value, closed.CloseDate),
            ({ State: BankAccountState.Opened} opened, MoneyDeposited dep) => new BankAccount(opened.Id, opened.Client, opened.Balance.Value + dep.Amount, opened.OpenDate.Value),
            ({ State: BankAccountState.Opened} opened, MoneyWithdrawn w) => new BankAccount(opened.Id, opened.Client, opened.Balance.Value - w.Amount, opened.OpenDate.Value),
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