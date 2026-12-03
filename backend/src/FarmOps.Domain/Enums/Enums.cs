namespace FarmOps.Domain.Enums;

public enum UserRole { Owner = 0, Manager = 1, Worker = 2 }

public enum UnitType { Pond = 0, Shed = 1, Herd = 2, Plot = 3, Pen = 4 }

public enum EnterpriseType { Fish = 0, Cattle = 1, Goat = 2, Poultry = 3, Vegetable = 4 }

public enum CycleStatus { Active = 0, Closed = 1 }

public enum ExpenseScope { Farm = 0, Enterprise = 1, Unit = 2, Cycle = 3 }

/// <summary>Operating costs enter cycle P&amp;L. Capital and non-farm spending is recorded but excluded from it.</summary>
public enum ExpenseNature { Operating = 0, Capital = 1, NonFarm = 2 }

public enum AllocationMethod { Equal = 0, HeadCount = 1, Area = 2 }

/// <summary>What a worker collected. Eggs and milk have a fixed product and unit; vegetables and other produce are named.</summary>
public enum CollectionKind { Eggs = 0, Milk = 1, Vegetable = 2, Other = 3 }

public enum LivestockEventKind { Birth = 0, Purchase = 1, Death = 2, Sold = 3, Slaughtered = 4, Lost = 5 }

public enum StockCategory { Feed = 0, Medicine = 1, Fertilizer = 2, Seed = 3, Other = 4 }

public enum StockMovementKind { In = 0, Use = 1, Adjust = 2 }

public enum AttendanceStatus { Absent = 0, HalfDay = 1, Present = 2 }

public enum WagePaymentKind { Salary = 0, Advance = 1 }

public enum MoneyAccountKind { Cash = 0, Bank = 1, MobileBanking = 2 }

/// <summary>Money moved by hand in the cash book. Sales, expenses and payments show up in it by themselves.</summary>
public enum AccountEntryKind { OwnerIn = 0, OwnerOut = 1, Transfer = 2, OtherIn = 3, OtherOut = 4 }

public enum SupplierEntryKind { Payment = 0, OpeningBalance = 1 }

public enum AnimalSex { Female = 0, Male = 1 }

public enum AnimalStatus { Active = 0, Sold = 1, Dead = 2 }

public enum AnimalPurpose { Fattening = 0, Dairy = 1, Breeding = 2 }

public enum AnimalEventKind { Breeding = 0, Calving = 1, Note = 2 }

public enum MilkSession { Morning = 0, Evening = 1 }

public enum AlertChannel { None = 0, Sms = 1, WhatsApp = 2 }

public enum NotificationStatus { Pending = 0, Sent = 1, Failed = 2, Skipped = 3 }
