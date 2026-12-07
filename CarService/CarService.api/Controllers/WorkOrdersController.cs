using CarService.Api.Dtos;
using CarService.Api.Errors;
using CarService.Api.Extensions;
using CarService.DAL.Data;
using CarService.DAL.Entities;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CarService.Api.Controllers;

[ApiController]
[Route("api/work-orders")]
public class WorkOrdersController : ControllerBase
{
    private readonly AppDbContext _db;

    public WorkOrdersController(AppDbContext db)
    {
        _db = db;
    }

    // GET /api/work-orders?status=InProgress&plateNumber=КХ5172НХ&page=1
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<PagedResult<WorkOrderListItemDto>>> GetAll(
        [FromQuery] WorkOrderQuery query,
        CancellationToken ct)
    {
        IQueryable<WorkOrder> orders = _db.WorkOrders.AsNoTracking();

        if (query.Status is not null)
        {
            orders = orders.Where(w => w.Status == query.Status);
        }

        if (!string.IsNullOrWhiteSpace(query.PlateNumber))
        {
            string normalizedPlate = query.PlateNumber.Trim().ToUpperInvariant();
            orders = orders.Where(w => w.PlateNumber.ToUpper() == normalizedPlate);
        }

        orders = query.Desc
            ? orders.OrderByDescending(w => w.CreatedAt).ThenByDescending(w => w.Id)
            : orders.OrderBy(w => w.CreatedAt).ThenBy(w => w.Id);

        return await orders
            .Select(w => new WorkOrderListItemDto(
                w.Id,
                w.Client.FullName,
                w.CarModel,
                w.PlateNumber,
                w.CreatedAt,
                w.Status,
                w.Lines.Count,
                w.Lines.Sum(l => l.Price)))
            .ToPagedResultAsync(query, ct);
    }

    // GET /api/work-orders/5
    [HttpGet("{id:int}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WorkOrderDetailsDto>> GetById(int id, CancellationToken ct)
    {
        return await LoadDetailsAsync(id, ct)
            ?? throw new NotFoundException("Замовлення на ремонт", id);
    }

    // POST /api/work-orders
    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<WorkOrderDetailsDto>> Create(
        CreateWorkOrderDto dto,
        CancellationToken ct)
    {
        if (!await _db.Clients.AnyAsync(c => c.Id == dto.ClientId, ct))
        {
            throw new NotFoundException("Клієнт", dto.ClientId);
        }

        var workOrder = new WorkOrder
        {
            ClientId = dto.ClientId,
            CarModel = dto.CarModel.Trim(),
            PlateNumber = dto.PlateNumber.Trim().ToUpperInvariant(),
            CreatedAt = DateTime.UtcNow,
            Status = WorkOrderStatus.New,
        };

        _db.WorkOrders.Add(workOrder);
        await _db.SaveChangesAsync(ct);

        var details = await LoadDetailsAsync(workOrder.Id, ct);
        return CreatedAtAction(nameof(GetById), new { id = workOrder.Id }, details);
    }

    // POST /api/work-orders/5/services
    [HttpPost("{id:int}/services")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<WorkOrderLineDto>> AddLine(
        int id,
        AddWorkOrderLineDto dto,
        CancellationToken ct)
    {
        var workOrder = await FindWorkOrderAsync(id, ct);
        EnsureLinesEditable(workOrder);

        var service = await _db.Services.FindAsync([dto.ServiceId], ct)
            ?? throw new NotFoundException("Послуга", dto.ServiceId);

        if (await _db.WorkOrderLines.AnyAsync(
                l => l.WorkOrderId == id && l.ServiceId == dto.ServiceId, ct))
        {
            throw new ConflictException(
                $"Послугу з id {dto.ServiceId} уже додано до замовлення {id}.");
        }

        var line = new WorkOrderLine
        {
            WorkOrderId = workOrder.Id,
            ServiceId = service.Id,
            Price = service.Price,
            Comment = string.IsNullOrWhiteSpace(dto.Comment) ? null : dto.Comment.Trim(),
        };

        _db.WorkOrderLines.Add(line);
        await _db.SaveChangesAsync(ct);

        return CreatedAtAction(
            nameof(GetById),
            new { id = workOrder.Id },
            new WorkOrderLineDto(
                line.Id,
                service.Id,
                service.Code,
                service.Name,
                line.Price,
                line.Comment));
    }

    // PUT /api/work-orders/5/services/12
    [HttpPut("{id:int}/services/{lineId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateLine(
        int id,
        int lineId,
        UpdateWorkOrderLineDto dto,
        CancellationToken ct)
    {
        var workOrder = await FindWorkOrderAsync(id, ct);
        EnsureLinesEditable(workOrder);

        var line = await FindLineAsync(workOrder.Id, lineId, ct);
        line.Comment = string.IsNullOrWhiteSpace(dto.Comment) ? null : dto.Comment.Trim();

        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    // DELETE /api/work-orders/5/services/12
    [HttpDelete("{id:int}/services/{lineId:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> RemoveLine(
        int id,
        int lineId,
        CancellationToken ct)
    {
        var workOrder = await FindWorkOrderAsync(id, ct);
        EnsureLinesEditable(workOrder);

        var line = await FindLineAsync(workOrder.Id, lineId, ct);
        _db.WorkOrderLines.Remove(line);

        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    // POST /api/work-orders/5/start (New -> InProgress)
    [HttpPost("{id:int}/start")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Start(int id, CancellationToken ct) =>
        ChangeStatusAsync(id, [WorkOrderStatus.New], WorkOrderStatus.InProgress, ct);

    // POST /api/work-orders/5/complete (InProgress -> Done)
    [HttpPost("{id:int}/complete")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Complete(int id, CancellationToken ct) =>
        ChangeStatusAsync(id, [WorkOrderStatus.InProgress], WorkOrderStatus.Done, ct);

    // POST /api/work-orders/5/pay (Done -> Paid)
    [HttpPost("{id:int}/pay")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Pay(int id, CancellationToken ct) =>
        ChangeStatusAsync(id, [WorkOrderStatus.Done], WorkOrderStatus.Paid, ct);

    // POST /api/work-orders/5/cancel (New, InProgress -> Cancelled)
    [HttpPost("{id:int}/cancel")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public Task<IActionResult> Cancel(int id, CancellationToken ct) =>
        ChangeStatusAsync(
            id,
            [WorkOrderStatus.New, WorkOrderStatus.InProgress],
            WorkOrderStatus.Cancelled,
            ct);

    private async Task<WorkOrderDetailsDto?> LoadDetailsAsync(int id, CancellationToken ct)
    {
        var raw = await _db.WorkOrders
            .AsNoTracking()
            .Where(w => w.Id == id)
            .Select(w => new
            {
                w.Id,
                w.ClientId,
                ClientName = w.Client.FullName,
                w.CarModel,
                w.PlateNumber,
                w.CreatedAt,
                w.Status,
                Services = w.Lines
                    .OrderBy(l => l.Id)
                    .Select(l => new WorkOrderLineDto(
                        l.Id,
                        l.ServiceId,
                        l.Service.Code,
                        l.Service.Name,
                        l.Price,
                        l.Comment))
                    .ToList()
            })
            .FirstOrDefaultAsync(ct);

        if (raw is null)
        {
            return null;
        }

        return new WorkOrderDetailsDto(
            raw.Id,
            raw.ClientId,
            raw.ClientName,
            raw.CarModel,
            raw.PlateNumber,
            raw.CreatedAt,
            raw.Status,
            raw.Services,
            raw.Services.Sum(s => s.Price));
    }

    private async Task<WorkOrder> FindWorkOrderAsync(int id, CancellationToken ct) =>
        await _db.WorkOrders.FindAsync([id], ct)
            ?? throw new NotFoundException("Замовлення на ремонт", id);

    private async Task<WorkOrderLine> FindLineAsync(int workOrderId, int lineId, CancellationToken ct) =>
        await _db.WorkOrderLines.FirstOrDefaultAsync(
                l => l.Id == lineId && l.WorkOrderId == workOrderId, ct)
            ?? throw new NotFoundException("Позиція замовлення", lineId);

    private static void EnsureLinesEditable(WorkOrder workOrder)
    {
        if (workOrder.Status is not (WorkOrderStatus.New or WorkOrderStatus.InProgress))
        {
            throw new ConflictException(
                $"Роботи можна змінювати лише у замовленнях зі статусами New або InProgress, поточний статус: {workOrder.Status}");
        }
    }

    private async Task<IActionResult> ChangeStatusAsync(
        int id,
        WorkOrderStatus[] allowedFrom,
        WorkOrderStatus to,
        CancellationToken ct)
    {
        var workOrder = await FindWorkOrderAsync(id, ct);

        if (!allowedFrom.Contains(workOrder.Status))
        {
            throw new ConflictException($"Перехід {workOrder.Status} → {to} недопустимий");
        }

        workOrder.Status = to;
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }
}