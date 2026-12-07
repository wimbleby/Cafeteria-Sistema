// Clases de la lógica que usan casi todas las pantallas (vista):
//   BonBun.Control   -> clases control (controlPedidos, controlCaja, ...)
//   BonBun.Contratos -> datos que se intercambian con las clases control (PedidoDto, PeticionPedidoLocal, ...)
//   BonBun.Comun     -> Resultado (Exito, Valor y Error) y Paginado
global using BonBun.Comun;
global using BonBun.Contratos;
global using BonBun.Control;
global using ErrorControl = BonBun.Comun.Error;
