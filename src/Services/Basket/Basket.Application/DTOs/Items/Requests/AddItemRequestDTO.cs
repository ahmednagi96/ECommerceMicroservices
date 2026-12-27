using System.ComponentModel.DataAnnotations;

namespace Basket.Application.DTOs.Items.Requests;

public record AddItemRequestDTO(
    Guid ProductId,
    [Range(1, 500)] int Quantity);