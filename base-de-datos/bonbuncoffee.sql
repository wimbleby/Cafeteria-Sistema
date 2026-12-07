-- =====================================================================
-- Bon&Bun Coffee — Base de datos "bonbuncoffee" (versión escuela, sin API)
--
-- Servidor: MySQL en esta computadora, 127.0.0.1, PUERTO 3306, usuario root.
-- Cómo usarlo: herramientas\2-crear-base-de-datos.bat (pide la contraseña de root)
--              o abrir este archivo en MySQL Workbench y ejecutarlo completo.
--
-- Modelo relacional: cada tabla tiene su clave primaria (id), las relaciones
-- usan claves foráneas (integridad referencial) y las reglas simples se
-- controlan con CHECK. Usuario es la entidad general y cliente / empleado
-- sus especializaciones (una tabla por entidad, unidas por usuario_id).
-- =====================================================================

CREATE DATABASE bonbuncoffee CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_ai_ci;
USE bonbuncoffee;

-- #####################################################################
-- V001__identidad_y_acceso
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee — Migración V001: identidad, acceso, sucursales y auditoría
-- Motor: MySQL 8.0.16 o superior (requiere CHECK y JSON)
-- Codificación: utf8mb4 / utf8mb4_0900_ai_ci
--
-- Convenciones:
--   * Tablas y columnas en snake_case y en español.
--   * Claves primarias BIGINT AUTO_INCREMENT llamadas "id".
--   * Todas las fechas se guardan en UTC con DATETIME(3). Las asigna el backend.
--   * Los estados se guardan como texto con CHECK (más fácil de ampliar que ENUM).
--   * No se borran registros con historia: se desactivan (archivo lógico).
--
-- IMPORTANTE: no edites esta migración una vez aplicada. Si necesitás
-- cambiar el esquema, creá V003__descripcion.sql. El backend guarda el
-- checksum de cada migración y se niega a arrancar si una ya aplicada cambió.
-- =====================================================================

-- ---------------------------------------------------------------------
-- Sucursales: la primera versión usa una sola, pero todo lo operativo
-- (empleados, mesas, cajas, inventario, pedidos) se vinculará a una.
-- ---------------------------------------------------------------------
CREATE TABLE sucursal (
    id              BIGINT       NOT NULL AUTO_INCREMENT,
    codigo          VARCHAR(20)  NOT NULL,
    nombre          VARCHAR(100) NOT NULL,
    direccion       VARCHAR(200) NULL,
    telefono        VARCHAR(30)  NULL,
    email           VARCHAR(254) NULL,
    zona_horaria    VARCHAR(64)  NOT NULL,
    activa          TINYINT(1)   NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)  NOT NULL,
    actualizado_en  DATETIME(3)  NOT NULL,
    CONSTRAINT pk_sucursal PRIMARY KEY (id),
    CONSTRAINT uq_sucursal_codigo UNIQUE (codigo)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Usuario: identidad común para clientes y empleados.
-- Los datos de identidad (nombre, apellido, email, teléfono) viven SOLO
-- acá; cliente y empleado guardan únicamente lo propio de cada perfil.
-- ---------------------------------------------------------------------
CREATE TABLE usuario (
    id                     BIGINT       NOT NULL AUTO_INCREMENT,
    email                  VARCHAR(254) NOT NULL,
    email_normalizado      VARCHAR(254) NOT NULL,
    password_hash          VARCHAR(255) NOT NULL,
    nombre                 VARCHAR(80)  NOT NULL,
    apellido               VARCHAR(80)  NOT NULL,
    telefono               VARCHAR(30)  NULL,
    tipo_cuenta            VARCHAR(10)  NOT NULL,
    activo                 TINYINT(1)   NOT NULL DEFAULT 1,
    debe_cambiar_password  TINYINT(1)   NOT NULL DEFAULT 0,
    intentos_fallidos      INT          NOT NULL DEFAULT 0,
    bloqueado_hasta        DATETIME(3)  NULL,
    sello_seguridad        CHAR(32)     NOT NULL,
    password_cambiada_en   DATETIME(3)  NULL,
    ultimo_acceso_en       DATETIME(3)  NULL,
    creado_en              DATETIME(3)  NOT NULL,
    actualizado_en         DATETIME(3)  NOT NULL,
    creado_por_id          BIGINT       NULL,
    CONSTRAINT pk_usuario PRIMARY KEY (id),
    CONSTRAINT uq_usuario_email_normalizado UNIQUE (email_normalizado),
    CONSTRAINT ck_usuario_tipo_cuenta CHECK (tipo_cuenta IN ('CLIENTE', 'EMPLEADO')),
    CONSTRAINT ck_usuario_intentos CHECK (intentos_fallidos >= 0),
    CONSTRAINT fk_usuario_creado_por FOREIGN KEY (creado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_usuario_tipo_activo ON usuario (tipo_cuenta, activo);
CREATE INDEX ix_usuario_apellido_nombre ON usuario (apellido, nombre);

-- ---------------------------------------------------------------------
-- Perfil de cliente (1 a 1 con usuario).
-- La fecha de nacimiento es opcional y solo se usa si el cliente la da.
-- El consentimiento de comunicaciones se guarda con fecha (trazabilidad).
-- ---------------------------------------------------------------------
CREATE TABLE cliente (
    id                               BIGINT      NOT NULL AUTO_INCREMENT,
    usuario_id                       BIGINT      NOT NULL,
    fecha_nacimiento                 DATE        NULL,
    acepta_comunicaciones            TINYINT(1)  NOT NULL DEFAULT 0,
    consentimiento_comunicaciones_en DATETIME(3) NULL,
    terminos_aceptados_en            DATETIME(3) NOT NULL,
    creado_en                        DATETIME(3) NOT NULL,
    actualizado_en                   DATETIME(3) NOT NULL,
    CONSTRAINT pk_cliente PRIMARY KEY (id),
    CONSTRAINT uq_cliente_usuario UNIQUE (usuario_id),
    CONSTRAINT fk_cliente_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Perfil de empleado (1 a 1 con usuario). Sin datos laborales sensibles:
-- nómina, asistencia legal y liquidación serán módulos aparte.
-- ---------------------------------------------------------------------
CREATE TABLE empleado (
    id              BIGINT      NOT NULL AUTO_INCREMENT,
    usuario_id      BIGINT      NOT NULL,
    legajo          VARCHAR(20) NOT NULL,
    fecha_ingreso   DATE        NULL,
    estado_laboral  VARCHAR(12) NOT NULL DEFAULT 'ACTIVO',
    creado_en       DATETIME(3) NOT NULL,
    actualizado_en  DATETIME(3) NOT NULL,
    CONSTRAINT pk_empleado PRIMARY KEY (id),
    CONSTRAINT uq_empleado_usuario UNIQUE (usuario_id),
    CONSTRAINT uq_empleado_legajo UNIQUE (legajo),
    CONSTRAINT ck_empleado_estado CHECK (estado_laboral IN ('ACTIVO', 'LICENCIA', 'BAJA')),
    CONSTRAINT fk_empleado_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Sucursales en las que trabaja cada empleado (N a N).
CREATE TABLE empleado_sucursal (
    empleado_id   BIGINT      NOT NULL,
    sucursal_id   BIGINT      NOT NULL,
    es_principal  TINYINT(1)  NOT NULL DEFAULT 0,
    asignado_en   DATETIME(3) NOT NULL,
    CONSTRAINT pk_empleado_sucursal PRIMARY KEY (empleado_id, sucursal_id),
    CONSTRAINT fk_empsuc_empleado FOREIGN KEY (empleado_id) REFERENCES empleado (id),
    CONSTRAINT fk_empsuc_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_empsuc_sucursal ON empleado_sucursal (sucursal_id);

-- ---------------------------------------------------------------------
-- Roles y permisos. Los permisos son el catálogo fijo de acciones que el
-- código verifica; los roles son configurables desde la aplicación.
-- ---------------------------------------------------------------------
CREATE TABLE rol (
    id              BIGINT       NOT NULL AUTO_INCREMENT,
    codigo          VARCHAR(40)  NOT NULL,
    nombre          VARCHAR(80)  NOT NULL,
    descripcion     VARCHAR(255) NULL,
    tipo_cuenta     VARCHAR(10)  NOT NULL,
    es_sistema      TINYINT(1)   NOT NULL DEFAULT 0,
    activo          TINYINT(1)   NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)  NOT NULL,
    actualizado_en  DATETIME(3)  NOT NULL,
    CONSTRAINT pk_rol PRIMARY KEY (id),
    CONSTRAINT uq_rol_codigo UNIQUE (codigo),
    CONSTRAINT ck_rol_tipo_cuenta CHECK (tipo_cuenta IN ('CLIENTE', 'EMPLEADO'))
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE TABLE permiso (
    id           BIGINT       NOT NULL AUTO_INCREMENT,
    codigo       VARCHAR(60)  NOT NULL,
    modulo       VARCHAR(40)  NOT NULL,
    nombre       VARCHAR(100) NOT NULL,
    descripcion  VARCHAR(255) NULL,
    orden        INT          NOT NULL DEFAULT 0,
    CONSTRAINT pk_permiso PRIMARY KEY (id),
    CONSTRAINT uq_permiso_codigo UNIQUE (codigo)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE TABLE rol_permiso (
    rol_id           BIGINT      NOT NULL,
    permiso_id       BIGINT      NOT NULL,
    asignado_en      DATETIME(3) NOT NULL,
    asignado_por_id  BIGINT      NULL,
    CONSTRAINT pk_rol_permiso PRIMARY KEY (rol_id, permiso_id),
    CONSTRAINT fk_rolperm_rol FOREIGN KEY (rol_id) REFERENCES rol (id),
    CONSTRAINT fk_rolperm_permiso FOREIGN KEY (permiso_id) REFERENCES permiso (id),
    CONSTRAINT fk_rolperm_asignado_por FOREIGN KEY (asignado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_rolperm_permiso ON rol_permiso (permiso_id);

CREATE TABLE usuario_rol (
    usuario_id       BIGINT      NOT NULL,
    rol_id           BIGINT      NOT NULL,
    asignado_en      DATETIME(3) NOT NULL,
    asignado_por_id  BIGINT      NULL,
    CONSTRAINT pk_usuario_rol PRIMARY KEY (usuario_id, rol_id),
    CONSTRAINT fk_usurol_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id),
    CONSTRAINT fk_usurol_rol FOREIGN KEY (rol_id) REFERENCES rol (id),
    CONSTRAINT fk_usurol_asignado_por FOREIGN KEY (asignado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_usurol_rol ON usuario_rol (rol_id);

-- ---------------------------------------------------------------------
-- Sesiones (tokens de refresco). Solo se guarda el hash SHA-256 del token,
-- nunca el token. Al refrescar, la sesión vieja se revoca y apunta a la
-- nueva (rotación). Reusar un token ya rotado revoca todas las sesiones.
-- ---------------------------------------------------------------------
CREATE TABLE sesion (
    id                  BIGINT       NOT NULL AUTO_INCREMENT,
    usuario_id          BIGINT       NOT NULL,
    token_hash          CHAR(64)     NOT NULL,
    creada_en           DATETIME(3)  NOT NULL,
    expira_en           DATETIME(3)  NOT NULL,
    ultimo_uso_en       DATETIME(3)  NULL,
    revocada_en         DATETIME(3)  NULL,
    motivo_revocacion   VARCHAR(40)  NULL,
    reemplazada_por_id  BIGINT       NULL,
    ip                  VARCHAR(45)  NULL,
    dispositivo         VARCHAR(200) NULL,
    CONSTRAINT pk_sesion PRIMARY KEY (id),
    CONSTRAINT uq_sesion_token_hash UNIQUE (token_hash),
    CONSTRAINT fk_sesion_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id),
    CONSTRAINT fk_sesion_reemplazo FOREIGN KEY (reemplazada_por_id) REFERENCES sesion (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_sesion_usuario_revocada ON sesion (usuario_id, revocada_en);

-- ---------------------------------------------------------------------
-- Configuración del sistema (clave/valor tipado). Acá viven las políticas
-- configurables (bloqueo por intentos, duración de sesiones, etc.).
-- ---------------------------------------------------------------------
CREATE TABLE configuracion (
    clave               VARCHAR(80)  NOT NULL,
    valor               VARCHAR(500) NOT NULL,
    tipo                VARCHAR(10)  NOT NULL,
    descripcion         VARCHAR(255) NULL,
    actualizado_en      DATETIME(3)  NOT NULL,
    actualizado_por_id  BIGINT       NULL,
    CONSTRAINT pk_configuracion PRIMARY KEY (clave),
    CONSTRAINT ck_configuracion_tipo CHECK (tipo IN ('ENTERO', 'DECIMAL', 'TEXTO', 'BOOLEANO')),
    CONSTRAINT fk_configuracion_usuario FOREIGN KEY (actualizado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Auditoría: registro de solo inserción. Nunca guarda contraseñas,
-- tokens ni datos de pago. Los triggers impiden modificar o borrar filas.
-- ---------------------------------------------------------------------
CREATE TABLE registro_auditoria (
    id           BIGINT       NOT NULL AUTO_INCREMENT,
    ocurrido_en  DATETIME(3)  NOT NULL,
    usuario_id   BIGINT       NULL,
    sucursal_id  BIGINT       NULL,
    accion       VARCHAR(60)  NOT NULL,
    entidad      VARCHAR(60)  NULL,
    entidad_id   VARCHAR(40)  NULL,
    resultado    VARCHAR(10)  NOT NULL,
    motivo       VARCHAR(255) NULL,
    detalle      JSON         NULL,
    ip           VARCHAR(45)  NULL,
    CONSTRAINT pk_registro_auditoria PRIMARY KEY (id),
    CONSTRAINT ck_auditoria_resultado CHECK (resultado IN ('EXITO', 'FALLO', 'DENEGADO')),
    CONSTRAINT fk_auditoria_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id),
    CONSTRAINT fk_auditoria_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_auditoria_fecha ON registro_auditoria (ocurrido_en);
CREATE INDEX ix_auditoria_usuario_fecha ON registro_auditoria (usuario_id, ocurrido_en);
CREATE INDEX ix_auditoria_accion_fecha ON registro_auditoria (accion, ocurrido_en);

-- Triggers de una sola sentencia: no necesitan DELIMITER (funcionan igual
-- desde DBeaver, desde la consola mysql y desde el migrador del backend).
CREATE TRIGGER trg_auditoria_sin_update BEFORE UPDATE ON registro_auditoria
FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'registro_auditoria es de solo insercion';

CREATE TRIGGER trg_auditoria_sin_delete BEFORE DELETE ON registro_auditoria
FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'registro_auditoria es de solo insercion';

-- #####################################################################
-- V002__datos_iniciales
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee — Migración V002: datos iniciales
-- Sucursal inicial, catálogo de permisos, roles del sistema,
-- permisos por rol y configuración por defecto.
--
-- NO crea usuarios: el primer superadministrador lo crea el backend al
-- arrancar, con los datos de "Arranque" en los secretos de usuario
-- (así la contraseña nunca queda escrita en un script ni en el repositorio).
-- =====================================================================

-- ---------------------------------------------------------------------
-- Sucursal inicial
-- ---------------------------------------------------------------------
INSERT INTO sucursal (codigo, nombre, direccion, telefono, email, zona_horaria, activa, creado_en, actualizado_en)
VALUES ('CENTRAL', 'Bon&Bun Coffee - Casa central', NULL, NULL, NULL, 'America/Argentina/Buenos_Aires', 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));

-- ---------------------------------------------------------------------
-- Catálogo de permisos.
-- Los módulos de etapas futuras ya tienen sus permisos para poder armar
-- roles desde ahora; las pantallas correspondientes aparecen como
-- "pendientes" hasta que se implementen.
-- ---------------------------------------------------------------------
INSERT INTO permiso (codigo, modulo, nombre, descripcion, orden) VALUES
('perfil.propio',               'perfil',        'Ver y editar mi perfil',            'Consultar y modificar los datos propios de la cuenta.', 10),

('usuarios.ver',                'usuarios',      'Ver usuarios',                      'Listar y consultar cuentas de clientes y empleados.', 100),
('usuarios.crear',              'usuarios',      'Crear empleados',                   'Dar de alta cuentas de empleados.', 110),
('usuarios.editar',             'usuarios',      'Editar usuarios y roles',           'Modificar datos y asignar roles a usuarios.', 120),
('usuarios.activar',            'usuarios',      'Activar o desactivar cuentas',      'Habilitar o deshabilitar el acceso de una cuenta.', 130),
('usuarios.restablecer_password','usuarios',     'Restablecer contraseñas',           'Generar una contraseña temporal para otra cuenta.', 140),

('roles.ver',                   'roles',         'Ver roles y permisos',              'Consultar roles y sus permisos.', 200),
('roles.gestionar',             'roles',         'Gestionar roles',                   'Crear roles y cambiar sus permisos.', 210),

('auditoria.ver',               'auditoria',     'Ver auditoría',                     'Consultar el registro de operaciones sensibles.', 300),

('sucursales.ver',              'sucursales',    'Ver sucursales',                    'Consultar sucursales.', 400),
('sucursales.gestionar',        'sucursales',    'Gestionar sucursales',              'Crear y modificar sucursales.', 410),
('sucursales.todas',            'sucursales',    'Acceso a todas las sucursales',     'Operar sobre cualquier sucursal, no solo las asignadas.', 420),

('configuracion.ver',           'configuracion', 'Ver configuración',                 'Consultar parámetros del sistema.', 500),
('configuracion.gestionar',     'configuracion', 'Gestionar configuración',           'Modificar parámetros del sistema.', 510),

('catalogo.ver',                'catalogo',      'Ver catálogo',                      'Consultar productos y categorías.', 600),
('catalogo.gestionar',          'catalogo',      'Gestionar catálogo',                'Crear y modificar productos y categorías.', 610),
('precios.gestionar',           'catalogo',      'Gestionar precios',                 'Modificar precios de productos y complementos.', 620),

('pedidos.propios',             'pedidos',       'Mis pedidos',                       'Hacer y consultar pedidos propios (clientes).', 700),
('pedidos.crear',               'pedidos',       'Tomar pedidos',                     'Registrar pedidos en el salón o mostrador.', 710),
('pedidos.ver',                 'pedidos',       'Ver pedidos',                       'Consultar pedidos de la sucursal.', 720),
('pedidos.gestionar',           'pedidos',       'Gestionar pedidos',                 'Modificar pedidos y cambiar estados autorizados.', 730),
('pedidos.cancelar',            'pedidos',       'Cancelar pedidos',                  'Cancelar pedidos según las reglas.', 740),

('mesas.ver',                   'mesas',         'Ver mesas',                         'Consultar el estado de las mesas.', 800),
('mesas.gestionar',             'mesas',         'Gestionar mesas',                   'Configurar mesas y asignar mozos.', 810),

('comandas.barra',              'preparacion',   'Comandas de barra',                 'Ver y actualizar comandas de bebidas.', 900),
('comandas.cocina',             'preparacion',   'Comandas de cocina',                'Ver y actualizar comandas de cocina.', 910),

('caja.operar',                 'caja',          'Operar caja',                       'Abrir turnos, cobrar y registrar movimientos.', 1000),
('caja.supervisar',             'caja',          'Supervisar caja',                   'Arqueos, diferencias, anulaciones y devoluciones.', 1010),

('inventario.ver',              'inventario',    'Ver inventario',                    'Consultar existencias y movimientos.', 1100),
('inventario.gestionar',        'inventario',    'Gestionar inventario',              'Registrar ingresos, mermas y transferencias.', 1110),
('inventario.ajustar',          'inventario',    'Ajustar inventario',                'Registrar ajustes autorizados de existencias.', 1120),

('recetas.ver',                 'recetas',       'Ver recetas',                       'Consultar recetas y su preparación.', 1200),
('recetas.gestionar',           'recetas',       'Gestionar recetas',                 'Crear y versionar recetas.', 1210),

('proveedores.gestionar',       'compras',       'Gestionar proveedores',             'Alta y modificación de proveedores.', 1300),
('compras.gestionar',           'compras',       'Gestionar compras',                 'Órdenes de compra y recepciones.', 1310),
('compras.aprobar',             'compras',       'Aprobar compras',                   'Aprobar órdenes de compra.', 1320),

('fidelizacion.propia',         'fidelizacion',  'Mis puntos',                        'Consultar y canjear puntos propios (clientes).', 1400),
('fidelizacion.gestionar',      'fidelizacion',  'Gestionar fidelización',            'Reglas de puntos, recompensas y niveles.', 1410),

('promociones.gestionar',       'promociones',   'Gestionar promociones',             'Crear y modificar promociones.', 1500),

('empleados.gestionar',         'empleados',     'Gestionar empleados',               'Fichas, turnos y asignaciones de sucursal.', 1600),

('reportes.sucursal',           'reportes',      'Reportes de sucursal',              'Indicadores de las sucursales asignadas.', 1700),
('reportes.global',             'reportes',      'Reportes globales',                 'Indicadores consolidados de todas las sucursales.', 1710);

-- ---------------------------------------------------------------------
-- Roles del sistema
-- ---------------------------------------------------------------------
INSERT INTO rol (codigo, nombre, descripcion, tipo_cuenta, es_sistema, activo, creado_en, actualizado_en) VALUES
('CLIENTE',    'Cliente',             'Cliente registrado de Bon&Bun.',                         'CLIENTE',  1, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('MOZO',       'Mozo',                'Atención de mesas y toma de pedidos.',                   'EMPLEADO', 1, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('CAJERO',     'Cajero',              'Cobros, pagos y operaciones de caja.',                   'EMPLEADO', 1, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('BARISTA',    'Barista',             'Preparación de bebidas en barra.',                       'EMPLEADO', 1, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('COCINERO',   'Cocinero',            'Preparación en cocina y pastelería.',                    'EMPLEADO', 1, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('ENCARGADO',  'Encargado de sucursal','Supervisión de la operación de su sucursal.',           'EMPLEADO', 1, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('GERENTE',    'Gerente',             'Indicadores, personal y aprobaciones.',                  'EMPLEADO', 1, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('ADMIN',      'Administrador',       'Configuración de productos, usuarios y parámetros.',     'EMPLEADO', 1, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('SUPERADMIN', 'Superadministrador',  'Configuración global de la plataforma y sucursales.',    'EMPLEADO', 1, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));

-- ---------------------------------------------------------------------
-- Permisos por rol
-- ---------------------------------------------------------------------
INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'CLIENTE' AND p.codigo IN ('perfil.propio', 'catalogo.ver', 'pedidos.propios', 'fidelizacion.propia');

INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'MOZO' AND p.codigo IN ('perfil.propio', 'catalogo.ver', 'pedidos.crear', 'pedidos.ver', 'mesas.ver');

INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'CAJERO' AND p.codigo IN ('perfil.propio', 'catalogo.ver', 'pedidos.ver', 'caja.operar');

INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'BARISTA' AND p.codigo IN ('perfil.propio', 'pedidos.ver', 'comandas.barra', 'recetas.ver', 'inventario.ver');

INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'COCINERO' AND p.codigo IN ('perfil.propio', 'pedidos.ver', 'comandas.cocina', 'recetas.ver', 'inventario.ver');

INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'ENCARGADO' AND p.codigo IN (
    -- Supervisa la sucursal: puede hacer todo lo que hacen mozos, cajeros, baristas y cocineros
    -- (así puede cubrir puestos y, por la regla de jerarquía, gestionar esas cuentas).
    'perfil.propio', 'usuarios.ver', 'usuarios.activar', 'usuarios.restablecer_password',
    'roles.ver', 'auditoria.ver', 'sucursales.ver', 'catalogo.ver',
    'pedidos.crear', 'pedidos.ver', 'pedidos.gestionar', 'pedidos.cancelar', 'mesas.ver', 'mesas.gestionar',
    'comandas.barra', 'comandas.cocina', 'caja.operar', 'caja.supervisar',
    'inventario.ver', 'inventario.gestionar', 'recetas.ver',
    'compras.gestionar', 'reportes.sucursal');

INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'GERENTE' AND p.codigo IN (
    -- Todo lo del encargado, más personal, catálogo, compras, promociones y reportes globales.
    'perfil.propio', 'usuarios.ver', 'usuarios.crear', 'usuarios.editar', 'usuarios.activar', 'usuarios.restablecer_password',
    'roles.ver', 'auditoria.ver', 'sucursales.ver', 'sucursales.todas', 'configuracion.ver',
    'catalogo.ver', 'catalogo.gestionar', 'precios.gestionar',
    'pedidos.crear', 'pedidos.ver', 'pedidos.gestionar', 'pedidos.cancelar', 'mesas.ver', 'mesas.gestionar',
    'comandas.barra', 'comandas.cocina', 'caja.operar', 'caja.supervisar',
    'inventario.ver', 'inventario.gestionar', 'inventario.ajustar',
    'recetas.ver', 'recetas.gestionar', 'proveedores.gestionar', 'compras.gestionar', 'compras.aprobar',
    'fidelizacion.gestionar', 'promociones.gestionar', 'empleados.gestionar',
    'reportes.sucursal', 'reportes.global');

-- El administrador tiene todo salvo gestionar sucursales (eso es del superadministrador).
-- Incluye los permisos de clientes para poder configurar ese rol; los espacios de
-- clientes (mis pedidos, mis puntos) además exigen tener una cuenta de cliente.
INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'ADMIN' AND p.codigo <> 'sucursales.gestionar';

-- El superadministrador tiene todos los permisos.
INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'SUPERADMIN';

-- ---------------------------------------------------------------------
-- Configuración por defecto (modificable sin tocar código)
-- ---------------------------------------------------------------------
INSERT INTO configuracion (clave, valor, tipo, descripcion, actualizado_en) VALUES
('seguridad.login.max_intentos',          '5',  'ENTERO', 'Intentos fallidos seguidos antes de bloquear la cuenta.', UTC_TIMESTAMP(3)),
('seguridad.login.minutos_bloqueo',       '15', 'ENTERO', 'Minutos que dura el bloqueo temporal.', UTC_TIMESTAMP(3)),
('seguridad.password.longitud_minima',    '8',  'ENTERO', 'Largo mínimo de contraseña.', UTC_TIMESTAMP(3)),
('seguridad.password_temporal.longitud',  '12', 'ENTERO', 'Largo de las contraseñas temporales generadas.', UTC_TIMESTAMP(3)),
('seguridad.sesion.minutos_token_acceso', '15', 'ENTERO', 'Vigencia del token de acceso, en minutos.', UTC_TIMESTAMP(3)),
('seguridad.sesion.dias_token_refresco',  '14', 'ENTERO', 'Vigencia de la sesión renovable, en días.', UTC_TIMESTAMP(3));

-- #####################################################################
-- V003__catalogo_y_clientes
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee — Migración V003: catálogo, precios por sucursal,
-- disponibilidad, imágenes y datos de clientes (favoritos y preferencias).
--
-- Modelo de precios:
--   * Cada variante (tamaño) y cada complemento tiene un PRECIO DE LISTA.
--   * Cada sucursal puede tener su PROPIO precio para cualquier variante o
--     complemento (precio_sucursal_*). Si no lo tiene, usa el de lista.
--   * El precio final lo calcula siempre el servidor.
--
-- No se borra nada que tenga historia: productos, variantes, complementos y
-- categorías se desactivan.
-- =====================================================================

-- ---------------------------------------------------------------------
-- Permiso nuevo: marcar productos como agotados o disponibles en una sucursal.
-- ---------------------------------------------------------------------
INSERT INTO permiso (codigo, modulo, nombre, descripcion, orden) VALUES
('catalogo.disponibilidad', 'catalogo', 'Cambiar disponibilidad', 'Marcar productos como agotados o disponibles en la sucursal.', 630);

INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE p.codigo = 'catalogo.disponibilidad' AND r.codigo IN ('ENCARGADO', 'GERENTE', 'ADMIN', 'SUPERADMIN');

-- La ciudad ayuda a distinguir sucursales con precios distintos.
ALTER TABLE sucursal ADD COLUMN ciudad VARCHAR(80) NULL AFTER direccion;

-- ---------------------------------------------------------------------
-- Imágenes de productos. Se guardan en la base (una sola copia de
-- seguridad cubre todo). El servidor valida tipo real, tamaño y medidas.
-- "codigo" es el identificador público (aleatorio, no adivinable).
-- ---------------------------------------------------------------------
CREATE TABLE imagen (
    id             BIGINT       NOT NULL AUTO_INCREMENT,
    codigo         CHAR(32)     NOT NULL,
    tipo_mime      VARCHAR(20)  NOT NULL,
    ancho          INT          NOT NULL,
    alto           INT          NOT NULL,
    tamano_bytes   INT          NOT NULL,
    sha256         CHAR(64)     NOT NULL,
    contenido      MEDIUMBLOB   NOT NULL,
    creado_en      DATETIME(3)  NOT NULL,
    creado_por_id  BIGINT       NULL,
    CONSTRAINT pk_imagen PRIMARY KEY (id),
    CONSTRAINT uq_imagen_codigo UNIQUE (codigo),
    CONSTRAINT ck_imagen_tipo CHECK (tipo_mime IN ('image/png', 'image/jpeg', 'image/webp')),
    CONSTRAINT ck_imagen_medidas CHECK (ancho > 0 AND alto > 0 AND tamano_bytes > 0),
    CONSTRAINT fk_imagen_creado_por FOREIGN KEY (creado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Categorías y productos
-- ---------------------------------------------------------------------
CREATE TABLE categoria (
    id              BIGINT       NOT NULL AUTO_INCREMENT,
    nombre          VARCHAR(60)  NOT NULL,
    descripcion     VARCHAR(255) NULL,
    orden           INT          NOT NULL DEFAULT 0,
    activa          TINYINT(1)   NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)  NOT NULL,
    actualizado_en  DATETIME(3)  NOT NULL,
    CONSTRAINT pk_categoria PRIMARY KEY (id),
    CONSTRAINT uq_categoria_nombre UNIQUE (nombre)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- sector: dónde se prepara (para las comandas de la etapa 6).
--   BARRA = bebidas, COCINA = platos y cosas que se calientan, MOSTRADOR = listo para entregar.
CREATE TABLE producto (
    id              BIGINT       NOT NULL AUTO_INCREMENT,
    categoria_id    BIGINT       NOT NULL,
    nombre          VARCHAR(80)  NOT NULL,
    descripcion     VARCHAR(500) NULL,
    sector          VARCHAR(10)  NOT NULL,
    imagen_id       BIGINT       NULL,
    orden           INT          NOT NULL DEFAULT 0,
    activo          TINYINT(1)   NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)  NOT NULL,
    actualizado_en  DATETIME(3)  NOT NULL,
    CONSTRAINT pk_producto PRIMARY KEY (id),
    CONSTRAINT uq_producto_nombre UNIQUE (nombre),
    CONSTRAINT ck_producto_sector CHECK (sector IN ('BARRA', 'COCINA', 'MOSTRADOR')),
    CONSTRAINT fk_producto_categoria FOREIGN KEY (categoria_id) REFERENCES categoria (id),
    CONSTRAINT fk_producto_imagen FOREIGN KEY (imagen_id) REFERENCES imagen (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_producto_categoria ON producto (categoria_id, activo, orden);

-- Variantes: tamaños o presentaciones ("Chico", "Grande", "Porción"...). Todo producto tiene al menos una.
CREATE TABLE producto_variante (
    id              BIGINT        NOT NULL AUTO_INCREMENT,
    producto_id     BIGINT        NOT NULL,
    nombre          VARCHAR(40)   NOT NULL,
    precio_lista    DECIMAL(12,2) NOT NULL,
    orden           INT           NOT NULL DEFAULT 0,
    activa          TINYINT(1)    NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)   NOT NULL,
    actualizado_en  DATETIME(3)   NOT NULL,
    CONSTRAINT pk_producto_variante PRIMARY KEY (id),
    CONSTRAINT uq_variante_producto_nombre UNIQUE (producto_id, nombre),
    CONSTRAINT ck_variante_precio CHECK (precio_lista > 0),
    CONSTRAINT fk_variante_producto FOREIGN KEY (producto_id) REFERENCES producto (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Complementos: grupos de opciones reutilizables ("Leche", "Extras"...)
-- con cuántas se pueden elegir (mínimo y máximo).
-- ---------------------------------------------------------------------
CREATE TABLE grupo_complemento (
    id              BIGINT       NOT NULL AUTO_INCREMENT,
    nombre          VARCHAR(60)  NOT NULL,
    descripcion     VARCHAR(255) NULL,
    minimo          INT          NOT NULL DEFAULT 0,
    maximo          INT          NOT NULL DEFAULT 1,
    orden           INT          NOT NULL DEFAULT 0,
    activo          TINYINT(1)   NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)  NOT NULL,
    actualizado_en  DATETIME(3)  NOT NULL,
    CONSTRAINT pk_grupo_complemento PRIMARY KEY (id),
    CONSTRAINT uq_grupo_complemento_nombre UNIQUE (nombre),
    CONSTRAINT ck_grupo_complemento_rango CHECK (minimo >= 0 AND maximo >= 1 AND maximo >= minimo AND maximo <= 20)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE TABLE complemento (
    id              BIGINT        NOT NULL AUTO_INCREMENT,
    grupo_id        BIGINT        NOT NULL,
    nombre          VARCHAR(60)   NOT NULL,
    precio_lista    DECIMAL(12,2) NOT NULL DEFAULT 0,
    orden           INT           NOT NULL DEFAULT 0,
    activo          TINYINT(1)    NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)   NOT NULL,
    actualizado_en  DATETIME(3)   NOT NULL,
    CONSTRAINT pk_complemento PRIMARY KEY (id),
    CONSTRAINT uq_complemento_grupo_nombre UNIQUE (grupo_id, nombre),
    CONSTRAINT ck_complemento_precio CHECK (precio_lista >= 0),
    CONSTRAINT fk_complemento_grupo FOREIGN KEY (grupo_id) REFERENCES grupo_complemento (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Qué grupos de complementos ofrece cada producto.
CREATE TABLE producto_grupo_complemento (
    producto_id  BIGINT NOT NULL,
    grupo_id     BIGINT NOT NULL,
    orden        INT    NOT NULL DEFAULT 0,
    CONSTRAINT pk_producto_grupo_complemento PRIMARY KEY (producto_id, grupo_id),
    CONSTRAINT fk_prodgrupo_producto FOREIGN KEY (producto_id) REFERENCES producto (id),
    CONSTRAINT fk_prodgrupo_grupo FOREIGN KEY (grupo_id) REFERENCES grupo_complemento (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_prodgrupo_grupo ON producto_grupo_complemento (grupo_id);

-- ---------------------------------------------------------------------
-- Precios propios de cada sucursal (si no hay fila, rige el precio de lista).
-- ---------------------------------------------------------------------
CREATE TABLE precio_sucursal_variante (
    sucursal_id         BIGINT        NOT NULL,
    variante_id         BIGINT        NOT NULL,
    precio              DECIMAL(12,2) NOT NULL,
    actualizado_en      DATETIME(3)   NOT NULL,
    actualizado_por_id  BIGINT        NULL,
    CONSTRAINT pk_precio_sucursal_variante PRIMARY KEY (sucursal_id, variante_id),
    CONSTRAINT ck_precio_sucursal_variante CHECK (precio > 0),
    CONSTRAINT fk_psv_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_psv_variante FOREIGN KEY (variante_id) REFERENCES producto_variante (id),
    CONSTRAINT fk_psv_usuario FOREIGN KEY (actualizado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE TABLE precio_sucursal_complemento (
    sucursal_id         BIGINT        NOT NULL,
    complemento_id      BIGINT        NOT NULL,
    precio              DECIMAL(12,2) NOT NULL,
    actualizado_en      DATETIME(3)   NOT NULL,
    actualizado_por_id  BIGINT        NULL,
    CONSTRAINT pk_precio_sucursal_complemento PRIMARY KEY (sucursal_id, complemento_id),
    CONSTRAINT ck_precio_sucursal_complemento CHECK (precio >= 0),
    CONSTRAINT fk_psc_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_psc_complemento FOREIGN KEY (complemento_id) REFERENCES complemento (id),
    CONSTRAINT fk_psc_usuario FOREIGN KEY (actualizado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Disponibilidad por sucursal (si no hay fila, el producto está disponible).
CREATE TABLE producto_sucursal (
    sucursal_id         BIGINT       NOT NULL,
    producto_id         BIGINT       NOT NULL,
    disponible          TINYINT(1)   NOT NULL DEFAULT 1,
    motivo              VARCHAR(120) NULL,
    actualizado_en      DATETIME(3)  NOT NULL,
    actualizado_por_id  BIGINT       NULL,
    CONSTRAINT pk_producto_sucursal PRIMARY KEY (sucursal_id, producto_id),
    CONSTRAINT fk_ps_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_ps_producto FOREIGN KEY (producto_id) REFERENCES producto (id),
    CONSTRAINT fk_ps_usuario FOREIGN KEY (actualizado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Clientes: sucursal preferida, notas, favoritos y preferencias
-- (por ejemplo "siempre con leche de avena").
-- ---------------------------------------------------------------------
ALTER TABLE cliente
    ADD COLUMN sucursal_preferida_id BIGINT NULL,
    ADD COLUMN notas_preferencias VARCHAR(300) NULL,
    ADD CONSTRAINT fk_cliente_sucursal_preferida FOREIGN KEY (sucursal_preferida_id) REFERENCES sucursal (id);

CREATE TABLE cliente_favorito (
    cliente_id   BIGINT      NOT NULL,
    producto_id  BIGINT      NOT NULL,
    creado_en    DATETIME(3) NOT NULL,
    CONSTRAINT pk_cliente_favorito PRIMARY KEY (cliente_id, producto_id),
    CONSTRAINT fk_favorito_cliente FOREIGN KEY (cliente_id) REFERENCES cliente (id),
    CONSTRAINT fk_favorito_producto FOREIGN KEY (producto_id) REFERENCES producto (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Una opción preferida por grupo (solo grupos de una sola elección).
CREATE TABLE cliente_preferencia (
    cliente_id      BIGINT      NOT NULL,
    grupo_id        BIGINT      NOT NULL,
    complemento_id  BIGINT      NOT NULL,
    actualizado_en  DATETIME(3) NOT NULL,
    CONSTRAINT pk_cliente_preferencia PRIMARY KEY (cliente_id, grupo_id),
    CONSTRAINT fk_preferencia_cliente FOREIGN KEY (cliente_id) REFERENCES cliente (id),
    CONSTRAINT fk_preferencia_grupo FOREIGN KEY (grupo_id) REFERENCES grupo_complemento (id),
    CONSTRAINT fk_preferencia_complemento FOREIGN KEY (complemento_id) REFERENCES complemento (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- #####################################################################
-- V004__carta_de_ejemplo
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee — Migración V004: carta de ejemplo
--
-- Carta de PRUEBA para empezar a usar el sistema. Todo se puede editar,
-- desactivar o reemplazar desde la app (Gestión > Catálogo). Los precios
-- son ilustrativos, en pesos, y son el precio de lista: cada sucursal
-- puede tener los suyos.
-- =====================================================================

INSERT INTO categoria (nombre, descripcion, orden, activa, creado_en, actualizado_en) VALUES
('Cafés', 'Clásicos de la barra, con el blend de la casa.', 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Especiales Bon&Bun', 'Las bebidas de la casa, inspiradas en Bon y Bun.', 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Sin café', 'Tés, chai, matcha y chocolate.', 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Frías', 'Para los días de calor.', 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Pastelería', 'Dulces de producción propia.', 50, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Salado', 'Tostados, toasts y algo más contundente.', 60, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Desayunos y meriendas', 'Combinaciones listas para elegir rápido.', 70, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));

INSERT INTO grupo_complemento (nombre, descripcion, minimo, maximo, orden, activo, creado_en, actualizado_en) VALUES
('Leche', 'Si no elegís ninguna, va con leche entera.', 0, 1, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Endulzante', 'Se sirve aparte.', 0, 1, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Extras', 'Hasta tres por bebida.', 0, 3, 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Pan', 'Si no elegís ninguno, va con pan de molde blanco.', 0, 1, 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Agregados', 'Hasta dos por plato.', 0, 2, 50, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));

INSERT INTO complemento (grupo_id, nombre, precio_lista, orden, activo, creado_en, actualizado_en)
SELECT g.id, 'Descremada', 0.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Leche' UNION ALL
SELECT g.id, 'Deslactosada', 0.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Leche' UNION ALL
SELECT g.id, 'Almendras', 900.00, 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Leche' UNION ALL
SELECT g.id, 'Avena', 900.00, 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Leche' UNION ALL
SELECT g.id, 'Coco', 900.00, 50, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Leche';

INSERT INTO complemento (grupo_id, nombre, precio_lista, orden, activo, creado_en, actualizado_en)
SELECT g.id, 'Azúcar', 0.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Endulzante' UNION ALL
SELECT g.id, 'Azúcar mascabo', 0.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Endulzante' UNION ALL
SELECT g.id, 'Edulcorante', 0.00, 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Endulzante' UNION ALL
SELECT g.id, 'Miel', 400.00, 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Endulzante';

INSERT INTO complemento (grupo_id, nombre, precio_lista, orden, activo, creado_en, actualizado_en)
SELECT g.id, 'Shot extra de espresso', 1100.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Extras' UNION ALL
SELECT g.id, 'Crema batida', 700.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Extras' UNION ALL
SELECT g.id, 'Jarabe de vainilla', 600.00, 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Extras' UNION ALL
SELECT g.id, 'Jarabe de caramelo', 600.00, 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Extras' UNION ALL
SELECT g.id, 'Jarabe de avellanas', 600.00, 50, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Extras' UNION ALL
SELECT g.id, 'Canela', 0.00, 60, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Extras';

INSERT INTO complemento (grupo_id, nombre, precio_lista, orden, activo, creado_en, actualizado_en)
SELECT g.id, 'Pan integral', 0.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Pan' UNION ALL
SELECT g.id, 'Pan de masa madre', 800.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Pan' UNION ALL
SELECT g.id, 'Pan sin TACC', 1500.00, 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Pan';

INSERT INTO complemento (grupo_id, nombre, precio_lista, orden, activo, creado_en, actualizado_en)
SELECT g.id, 'Huevo', 900.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Agregados' UNION ALL
SELECT g.id, 'Palta', 1300.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Agregados' UNION ALL
SELECT g.id, 'Tomate', 500.00, 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Agregados' UNION ALL
SELECT g.id, 'Queso extra', 900.00, 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM grupo_complemento g WHERE g.nombre = 'Agregados';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Espresso', 'Corto e intenso, con el blend de la casa.', 'BARRA', 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Cafés';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Simple', 3200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Espresso' UNION ALL
SELECT p.id, 'Doble', 4100.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Espresso';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Espresso' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Espresso';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Americano', 'Espresso alargado con agua caliente.', 'BARRA', 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Cafés';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 3600.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Americano';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Americano' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Americano' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Americano';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Cortado', 'Espresso con un toque de leche.', 'BARRA', 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Cafés';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 3700.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Cortado';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Cortado' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Cortado' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Cortado';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Café con leche', 'Mitad café, mitad leche cremosa.', 'BARRA', 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Cafés';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Chico', 4000.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Café con leche' UNION ALL
SELECT p.id, 'Mediano', 4600.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Café con leche' UNION ALL
SELECT p.id, 'Grande', 5200.00, 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Café con leche';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Café con leche' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Café con leche' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Café con leche';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Capuccino', 'Espresso, leche y mucha espuma, con cacao por arriba.', 'BARRA', 50, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Cafés';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Mediano', 5000.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Capuccino' UNION ALL
SELECT p.id, 'Grande', 5700.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Capuccino';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Capuccino' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Capuccino' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Capuccino';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Latte', 'Espresso con leche texturizada y poca espuma.', 'BARRA', 60, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Cafés';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Mediano', 5000.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Latte' UNION ALL
SELECT p.id, 'Grande', 5700.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Latte';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Latte' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Latte' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Latte';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Flat white', 'Doble espresso con leche sedosa.', 'BARRA', 70, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Cafés';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 5300.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Flat white';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Flat white' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Flat white' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Flat white';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Mocaccino', 'Espresso, chocolate y leche.', 'BARRA', 80, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Cafés';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Mediano', 5500.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Mocaccino' UNION ALL
SELECT p.id, 'Grande', 6200.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Mocaccino';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Mocaccino' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Mocaccino' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Mocaccino';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Bon Latte', 'Latte de vainilla con crema batida y copos blancos. Dulce como Bon.', 'BARRA', 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Especiales Bon&Bun';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Mediano', 6200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Bon Latte' UNION ALL
SELECT p.id, 'Grande', 6900.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Bon Latte';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Bon Latte' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Bon Latte' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Bon Latte';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Bun Black', 'Espresso doble con cacao amargo y un toque de naranja. Rebelde como Bun.', 'BARRA', 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Especiales Bon&Bun';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 5200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Bun Black';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Bun Black' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Bun Black';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Latte Lila', 'Latte de lavanda, el color lila de la casa.', 'BARRA', 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Especiales Bon&Bun';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Mediano', 6400.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Latte Lila' UNION ALL
SELECT p.id, 'Grande', 7100.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Latte Lila';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Latte Lila' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Latte Lila' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Latte Lila';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Caramel macchiato', 'Leche, vainilla, espresso y salsa de caramelo.', 'BARRA', 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Especiales Bon&Bun';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Mediano', 6000.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Caramel macchiato' UNION ALL
SELECT p.id, 'Grande', 6700.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Caramel macchiato';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Caramel macchiato' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Caramel macchiato' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Caramel macchiato';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Té en hebras', 'Negro, verde o frutos rojos: preguntá por las variedades del día.', 'BARRA', 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Sin café';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 3500.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Té en hebras';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Té en hebras';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Chai latte', 'Té especiado con leche.', 'BARRA', 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Sin café';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Mediano', 5200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Chai latte' UNION ALL
SELECT p.id, 'Grande', 5900.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Chai latte';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Chai latte' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Chai latte';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Matcha latte', 'Té verde matcha con leche.', 'BARRA', 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Sin café';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Mediano', 6000.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Matcha latte' UNION ALL
SELECT p.id, 'Grande', 6700.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Matcha latte';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Matcha latte' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Matcha latte';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Submarino', 'Leche caliente con una barra de chocolate.', 'BARRA', 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Sin café';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 5400.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Submarino';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Submarino';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Chocolate caliente', 'Chocolate espeso, bien de invierno.', 'BARRA', 50, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Sin café';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Mediano', 5200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Chocolate caliente' UNION ALL
SELECT p.id, 'Grande', 5900.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Chocolate caliente';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Chocolate caliente' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Chocolate caliente';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Iced latte', 'Espresso, leche fría y hielo.', 'BARRA', 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Frías';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Mediano', 5600.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Iced latte' UNION ALL
SELECT p.id, 'Grande', 6300.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Iced latte';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Iced latte' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Iced latte' UNION ALL
SELECT p.id, g.id, 30 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Iced latte';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Cold brew', 'Café de extracción en frío durante 16 horas.', 'BARRA', 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Frías';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 5400.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Cold brew';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Cold brew';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Frappé de caramelo', 'Café, leche, hielo y caramelo, todo licuado.', 'BARRA', 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Frías';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Grande', 6800.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Frappé de caramelo';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Frappé de caramelo' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Extras' WHERE p.nombre = 'Frappé de caramelo';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Limonada', 'Con menta y jengibre.', 'BARRA', 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Frías';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Vaso', 4200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Limonada' UNION ALL
SELECT p.id, 'Jarra', 9800.00, 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Limonada';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Licuado de frutas', 'Frutas de estación con agua o leche.', 'BARRA', 50, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Frías';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 5600.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Licuado de frutas';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Licuado de frutas';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Agua mineral', NULL, 'MOSTRADOR', 60, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Frías';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, '500 ml', 2200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Agua mineral';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Medialuna de manteca', NULL, 'MOSTRADOR', 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Pastelería';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Unidad', 1400.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Medialuna de manteca';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Medialuna de jamón y queso', 'Caliente.', 'COCINA', 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Pastelería';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Unidad', 2900.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Medialuna de jamón y queso';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Alfajor de maicena', 'Con dulce de leche y coco.', 'MOSTRADOR', 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Pastelería';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Unidad', 2200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Alfajor de maicena';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Cookie Doble Cabeza', 'Mitad vainilla, mitad chocolate, como Bon y Bun.', 'MOSTRADOR', 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Pastelería';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Unidad', 2800.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Cookie Doble Cabeza';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Brownie con nueces', NULL, 'MOSTRADOR', 50, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Pastelería';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Porción', 3600.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Brownie con nueces';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Budín de limón', NULL, 'MOSTRADOR', 60, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Pastelería';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Porción', 3200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Budín de limón';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Cheesecake de frutos rojos', NULL, 'MOSTRADOR', 70, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Pastelería';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Porción', 6200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Cheesecake de frutos rojos';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Carrot cake', 'Con frosting de queso crema.', 'MOSTRADOR', 80, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Pastelería';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Porción', 5900.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Carrot cake';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Tostado de jamón y queso', NULL, 'COCINA', 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Salado';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 7200.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Tostado de jamón y queso';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Pan' WHERE p.nombre = 'Tostado de jamón y queso' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Agregados' WHERE p.nombre = 'Tostado de jamón y queso';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Avocado toast', 'Palta, huevo poché y semillas.', 'COCINA', 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Salado';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 8900.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Avocado toast';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Pan' WHERE p.nombre = 'Avocado toast' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Agregados' WHERE p.nombre = 'Avocado toast';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Croissant de jamón y queso', NULL, 'COCINA', 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Salado';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 6400.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Croissant de jamón y queso';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Agregados' WHERE p.nombre = 'Croissant de jamón y queso';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Wrap de pollo', 'Pollo grillado, hojas verdes y aderezo de yogur.', 'COCINA', 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Salado';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 8600.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Wrap de pollo';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Bowl de yogur y granola', 'Con frutas de estación y miel.', 'MOSTRADOR', 50, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Salado';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 6800.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Bowl de yogur y granola';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Desayuno Bon&Bun', 'Café con leche mediano, dos medialunas y jugo de naranja.', 'BARRA', 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Desayunos y meriendas';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 8900.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Desayuno Bon&Bun';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Desayuno Bon&Bun' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Desayuno Bon&Bun';

INSERT INTO producto (categoria_id, nombre, descripcion, sector, orden, activo, creado_en, actualizado_en)
SELECT c.id, 'Merienda Bun', 'Un café a elección y una porción de torta del día.', 'BARRA', 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM categoria c WHERE c.nombre = 'Desayunos y meriendas';
INSERT INTO producto_variante (producto_id, nombre, precio_lista, orden, activa, creado_en, actualizado_en)
SELECT p.id, 'Único', 9800.00, 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM producto p WHERE p.nombre = 'Merienda Bun';
INSERT INTO producto_grupo_complemento (producto_id, grupo_id, orden)
SELECT p.id, g.id, 10 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Leche' WHERE p.nombre = 'Merienda Bun' UNION ALL
SELECT p.id, g.id, 20 FROM producto p JOIN grupo_complemento g ON g.nombre = 'Endulzante' WHERE p.nombre = 'Merienda Bun';

-- #####################################################################
-- V005__tamanos_por_categoria
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee — Migración V005: tamaños solo en las categorías que los usan
--
-- Las bebidas se venden en tamaños (Pequeño, Mediano, Grande...). El resto
-- (pastelería, salado, combos) tiene un solo precio. La categoría indica
-- cuál de los dos casos es, y el servidor no deja cargar varios tamaños en
-- una categoría que no los usa.
-- =====================================================================

ALTER TABLE categoria ADD COLUMN usa_tamanos TINYINT(1) NOT NULL DEFAULT 0 AFTER descripcion;

UPDATE categoria SET usa_tamanos = 1, actualizado_en = UTC_TIMESTAMP(3)
WHERE nombre IN ('Cafés', 'Especiales Bon&Bun', 'Sin café', 'Frías');

-- Nombre de tamaño unificado con el selector de la app.
UPDATE producto_variante SET nombre = 'Pequeño', actualizado_en = UTC_TIMESTAMP(3) WHERE nombre = 'Chico';

-- #####################################################################
-- V006__mesas_pedidos_y_delivery
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee — Migración V006: mesas, pedidos, direcciones y delivery
--
-- Canales de un pedido:
--   SALON      mesa del local, lo carga el mozo o la caja (se pueden sumar rondas)
--   MOSTRADOR  lo carga la caja, para consumir en el local sin mesa o llevar
--   RETIRO     el cliente pide desde la app y lo retira
--   DELIVERY   el cliente pide desde la app y se lo llevan (reparto propio;
--              "origen" deja lugar a PedidosYa, Rappi, etc.)
--
-- Los ítems guardan nombre y precio del momento (si después cambia la
-- carta, el pedido no cambia). Cada cambio de estado queda en el historial.
-- =====================================================================

-- ---------------------------------------------------------------------
-- Permisos: la caja también toma pedidos (mostrador) y atiende los de la app.
-- ---------------------------------------------------------------------
INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'CAJERO' AND p.codigo IN ('pedidos.crear', 'pedidos.gestionar', 'mesas.ver')
  AND NOT EXISTS (SELECT 1 FROM rol_permiso rp WHERE rp.rol_id = r.id AND rp.permiso_id = p.id);

-- ---------------------------------------------------------------------
-- Ubicación de la sucursal y configuración de retiro y delivery.
-- ---------------------------------------------------------------------
ALTER TABLE sucursal
    ADD COLUMN latitud               DECIMAL(9,6)  NULL,
    ADD COLUMN longitud              DECIMAL(9,6)  NULL,
    ADD COLUMN retiro_activo         TINYINT(1)    NOT NULL DEFAULT 1,
    ADD COLUMN delivery_activo       TINYINT(1)    NOT NULL DEFAULT 0,
    ADD COLUMN delivery_radio_km     DECIMAL(5,2)  NOT NULL DEFAULT 4.00,
    ADD COLUMN delivery_costo        DECIMAL(12,2) NOT NULL DEFAULT 0,
    ADD COLUMN delivery_gratis_desde DECIMAL(12,2) NULL;

ALTER TABLE sucursal
    ADD CONSTRAINT ck_sucursal_delivery CHECK (delivery_radio_km > 0 AND delivery_radio_km <= 50
        AND delivery_costo >= 0 AND (delivery_gratis_desde IS NULL OR delivery_gratis_desde > 0)),
    ADD CONSTRAINT ck_sucursal_coordenadas CHECK ((latitud IS NULL AND longitud IS NULL)
        OR (latitud BETWEEN -90 AND 90 AND longitud BETWEEN -180 AND 180));

-- ---------------------------------------------------------------------
-- Mesas (un solo sector por ahora; la capacidad es orientativa).
-- ---------------------------------------------------------------------
CREATE TABLE mesa (
    id              BIGINT      NOT NULL AUTO_INCREMENT,
    sucursal_id     BIGINT      NOT NULL,
    numero          INT         NOT NULL,
    capacidad       INT         NOT NULL DEFAULT 4,
    activa          TINYINT(1)  NOT NULL DEFAULT 1,
    creado_en       DATETIME(3) NOT NULL,
    actualizado_en  DATETIME(3) NOT NULL,
    CONSTRAINT pk_mesa PRIMARY KEY (id),
    CONSTRAINT uq_mesa_sucursal_numero UNIQUE (sucursal_id, numero),
    CONSTRAINT ck_mesa_numero CHECK (numero BETWEEN 1 AND 9999),
    CONSTRAINT ck_mesa_capacidad CHECK (capacidad BETWEEN 1 AND 50),
    CONSTRAINT fk_mesa_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Direcciones de entrega de los clientes. Las coordenadas se obtienen al
-- guardarlas (geocodificación); sin coordenadas no se puede pedir delivery.
-- ---------------------------------------------------------------------
CREATE TABLE cliente_direccion (
    id              BIGINT       NOT NULL AUTO_INCREMENT,
    cliente_id      BIGINT       NOT NULL,
    alias           VARCHAR(40)  NOT NULL,
    calle_numero    VARCHAR(120) NOT NULL,
    piso_depto      VARCHAR(40)  NULL,
    ciudad          VARCHAR(80)  NOT NULL,
    referencias     VARCHAR(200) NULL,
    latitud         DECIMAL(9,6) NULL,
    longitud        DECIMAL(9,6) NULL,
    activa          TINYINT(1)   NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)  NOT NULL,
    actualizado_en  DATETIME(3)  NOT NULL,
    CONSTRAINT pk_cliente_direccion PRIMARY KEY (id),
    CONSTRAINT fk_direccion_cliente FOREIGN KEY (cliente_id) REFERENCES cliente (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_direccion_cliente ON cliente_direccion (cliente_id, activa);

-- ---------------------------------------------------------------------
-- Número corto de pedido por sucursal y día (el que se canta en el mostrador).
-- ---------------------------------------------------------------------
CREATE TABLE contador_pedido (
    sucursal_id  BIGINT NOT NULL,
    fecha        DATE   NOT NULL,
    ultimo       INT    NOT NULL,
    CONSTRAINT pk_contador_pedido PRIMARY KEY (sucursal_id, fecha),
    CONSTRAINT fk_contador_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Pedidos
-- ---------------------------------------------------------------------
CREATE TABLE pedido (
    id                    BIGINT        NOT NULL AUTO_INCREMENT,
    sucursal_id           BIGINT        NOT NULL,
    fecha_local           DATE          NOT NULL,
    numero                INT           NOT NULL,
    canal                 VARCHAR(10)   NOT NULL,
    origen                VARCHAR(12)   NOT NULL,
    estado                VARCHAR(16)   NOT NULL,
    cliente_usuario_id    BIGINT        NULL,
    mesa_id               BIGINT        NULL,
    comensales            INT           NULL,
    nombre_cliente        VARCHAR(80)   NULL,
    telefono_contacto     VARCHAR(30)   NULL,
    direccion_texto       VARCHAR(300)  NULL,
    direccion_latitud     DECIMAL(9,6)  NULL,
    direccion_longitud    DECIMAL(9,6)  NULL,
    distancia_km          DECIMAL(6,2)  NULL,
    notas                 VARCHAR(300)  NULL,
    subtotal              DECIMAL(12,2) NOT NULL DEFAULT 0,
    costo_envio           DECIMAL(12,2) NOT NULL DEFAULT 0,
    total                 DECIMAL(12,2) NOT NULL DEFAULT 0,
    codigo_externo        VARCHAR(60)   NULL,
    clave_idempotencia    CHAR(36)      NULL,
    creado_por_id         BIGINT        NULL,
    creado_en             DATETIME(3)   NOT NULL,
    actualizado_en        DATETIME(3)   NOT NULL,
    cerrado_en            DATETIME(3)   NULL,
    motivo_cancelacion    VARCHAR(200)  NULL,
    CONSTRAINT pk_pedido PRIMARY KEY (id),
    CONSTRAINT uq_pedido_numero UNIQUE (sucursal_id, fecha_local, numero),
    CONSTRAINT uq_pedido_idempotencia UNIQUE (creado_por_id, clave_idempotencia),
    CONSTRAINT ck_pedido_canal CHECK (canal IN ('SALON', 'MOSTRADOR', 'RETIRO', 'DELIVERY')),
    CONSTRAINT ck_pedido_origen CHECK (origen IN ('APP', 'CAJA', 'MOZO', 'PEDIDOSYA', 'RAPPI', 'OTRO')),
    CONSTRAINT ck_pedido_estado CHECK (estado IN ('ABIERTO', 'CUENTA_PEDIDA', 'PENDIENTE', 'CONFIRMADO', 'EN_PREPARACION',
        'LISTO', 'EN_CAMINO', 'ENTREGADO', 'CERRADO', 'CANCELADO', 'RECHAZADO')),
    CONSTRAINT ck_pedido_importes CHECK (subtotal >= 0 AND costo_envio >= 0 AND total >= 0),
    CONSTRAINT fk_pedido_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_pedido_cliente FOREIGN KEY (cliente_usuario_id) REFERENCES usuario (id),
    CONSTRAINT fk_pedido_mesa FOREIGN KEY (mesa_id) REFERENCES mesa (id),
    CONSTRAINT fk_pedido_creado_por FOREIGN KEY (creado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_pedido_sucursal_estado ON pedido (sucursal_id, estado, creado_en);
CREATE INDEX ix_pedido_cliente ON pedido (cliente_usuario_id, creado_en);
CREATE INDEX ix_pedido_mesa_estado ON pedido (mesa_id, estado);

-- Ítems: nombre y precio históricos. "ronda" agrupa lo que se pidió junto
-- en una mesa; "sector" y "estado" los usan las comandas (etapa 6).
CREATE TABLE pedido_item (
    id               BIGINT        NOT NULL AUTO_INCREMENT,
    pedido_id        BIGINT        NOT NULL,
    ronda            INT           NOT NULL DEFAULT 1,
    producto_id      BIGINT        NOT NULL,
    variante_id      BIGINT        NOT NULL,
    nombre_producto  VARCHAR(80)   NOT NULL,
    nombre_variante  VARCHAR(40)   NOT NULL,
    sector           VARCHAR(10)   NOT NULL,
    precio_unitario  DECIMAL(12,2) NOT NULL,
    cantidad         INT           NOT NULL,
    subtotal         DECIMAL(12,2) NOT NULL,
    notas            VARCHAR(200)  NULL,
    estado           VARCHAR(12)   NOT NULL DEFAULT 'PENDIENTE',
    anulado          TINYINT(1)    NOT NULL DEFAULT 0,
    motivo_anulacion VARCHAR(200)  NULL,
    creado_en        DATETIME(3)   NOT NULL,
    creado_por_id    BIGINT        NULL,
    CONSTRAINT pk_pedido_item PRIMARY KEY (id),
    CONSTRAINT ck_item_cantidad CHECK (cantidad BETWEEN 1 AND 50),
    CONSTRAINT ck_item_importes CHECK (precio_unitario >= 0 AND subtotal >= 0),
    CONSTRAINT ck_item_estado CHECK (estado IN ('PENDIENTE', 'EN_PREPARACION', 'LISTO', 'ENTREGADO')),
    CONSTRAINT fk_item_pedido FOREIGN KEY (pedido_id) REFERENCES pedido (id),
    CONSTRAINT fk_item_producto FOREIGN KEY (producto_id) REFERENCES producto (id),
    CONSTRAINT fk_item_variante FOREIGN KEY (variante_id) REFERENCES producto_variante (id),
    CONSTRAINT fk_item_creado_por FOREIGN KEY (creado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_item_pedido ON pedido_item (pedido_id);

CREATE TABLE pedido_item_complemento (
    id              BIGINT        NOT NULL AUTO_INCREMENT,
    item_id         BIGINT        NOT NULL,
    complemento_id  BIGINT        NOT NULL,
    nombre          VARCHAR(60)   NOT NULL,
    precio          DECIMAL(12,2) NOT NULL,
    CONSTRAINT pk_pedido_item_complemento PRIMARY KEY (id),
    CONSTRAINT fk_itemcomp_item FOREIGN KEY (item_id) REFERENCES pedido_item (id),
    CONSTRAINT fk_itemcomp_complemento FOREIGN KEY (complemento_id) REFERENCES complemento (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_itemcomp_item ON pedido_item_complemento (item_id);

-- Historial de estados. La API solo inserta. (Sin triggers a propósito: crear
-- triggers con el registro binario activo exige un permiso extra en MySQL.)
CREATE TABLE pedido_historial (
    id               BIGINT       NOT NULL AUTO_INCREMENT,
    pedido_id        BIGINT       NOT NULL,
    estado_anterior  VARCHAR(16)  NULL,
    estado_nuevo     VARCHAR(16)  NOT NULL,
    usuario_id       BIGINT       NULL,
    motivo           VARCHAR(200) NULL,
    ocurrido_en      DATETIME(3)  NOT NULL,
    CONSTRAINT pk_pedido_historial PRIMARY KEY (id),
    CONSTRAINT fk_historial_pedido FOREIGN KEY (pedido_id) REFERENCES pedido (id),
    CONSTRAINT fk_historial_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_historial_pedido ON pedido_historial (pedido_id, ocurrido_en);

-- ---------------------------------------------------------------------
-- 40 mesas de ejemplo en la casa central (se editan desde la app).
-- ---------------------------------------------------------------------
INSERT INTO mesa (sucursal_id, numero, capacidad, activa, creado_en, actualizado_en)
SELECT s.id, n.numero, CASE WHEN n.numero <= 12 THEN 2 WHEN n.numero <= 32 THEN 4 ELSE 6 END, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)
FROM sucursal s
JOIN (
    SELECT d.d * 10 + u.u + 1 AS numero
    FROM (SELECT 0 AS d UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3) d
    CROSS JOIN (SELECT 0 AS u UNION ALL SELECT 1 UNION ALL SELECT 2 UNION ALL SELECT 3 UNION ALL SELECT 4
                UNION ALL SELECT 5 UNION ALL SELECT 6 UNION ALL SELECT 7 UNION ALL SELECT 8 UNION ALL SELECT 9) u
) n
WHERE s.codigo = 'CENTRAL';

-- #####################################################################
-- V007__apodo_cliente
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee - V007: apodo opcional del cliente
-- Lo elige al registrarse (o después, en Mi cuenta). La app lo usa para
-- saludarlo. Es un dato personal: se borra al eliminar la cuenta.
-- =====================================================================

ALTER TABLE cliente ADD COLUMN apodo VARCHAR(30) NULL AFTER usuario_id;

-- #####################################################################
-- V008__comandas_y_caja
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee - V008: comandas (barra y cocina) y caja
--
-- Comandas: cada producto del pedido avanza PENDIENTE -> EN_PREPARACION
--   -> LISTO -> ENTREGADO y se guardan los tiempos. Lo que es de mostrador
--   (pastelería envasada, agua) no pasa por barra ni cocina: nace LISTO.
-- Caja: cada sucursal tiene una o más cajas; en cada una se abre un turno
--   con un fondo inicial, se cobran pedidos (uno o varios medios, en partes),
--   se registran ingresos y egresos de efectivo y se cierra con arqueo.
-- Medios: EFECTIVO, DEBITO, CREDITO, TRANSFERENCIA, QR, NFC. Se registran a
--   mano; "proveedor" y "referencia" quedan para integrar un servicio de
--   cobro más adelante. Nunca se guardan números de tarjeta.
-- =====================================================================

-- ---------------------------------------------------------------------
-- Pedidos: cuánto se cobró (suma de los cobros vigentes) y tiempos de preparación
-- ---------------------------------------------------------------------
ALTER TABLE pedido ADD COLUMN pagado DECIMAL(12,2) NOT NULL DEFAULT 0 AFTER total;
ALTER TABLE pedido ADD CONSTRAINT ck_pedido_pagado CHECK (pagado >= 0);

-- V006 dejó la columna corta para 'EN_PREPARACION' (14 caracteres).
ALTER TABLE pedido_item MODIFY COLUMN estado VARCHAR(16) NOT NULL DEFAULT 'PENDIENTE';

ALTER TABLE pedido_item
    ADD COLUMN iniciado_en  DATETIME(3) NULL AFTER estado,
    ADD COLUMN listo_en     DATETIME(3) NULL AFTER iniciado_en,
    ADD COLUMN entregado_en DATETIME(3) NULL AFTER listo_en;

UPDATE pedido_item SET estado = 'LISTO', listo_en = creado_en WHERE sector = 'MOSTRADOR' AND estado = 'PENDIENTE';

CREATE INDEX ix_item_sector_estado ON pedido_item (sector, estado);

-- ---------------------------------------------------------------------
-- Cajas (puestos de cobro) de cada sucursal
-- ---------------------------------------------------------------------
CREATE TABLE caja (
    id              BIGINT       NOT NULL AUTO_INCREMENT,
    sucursal_id     BIGINT       NOT NULL,
    nombre          VARCHAR(40)  NOT NULL,
    activa          TINYINT(1)   NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)  NOT NULL,
    actualizado_en  DATETIME(3)  NOT NULL,
    CONSTRAINT pk_caja PRIMARY KEY (id),
    CONSTRAINT uq_caja_nombre UNIQUE (sucursal_id, nombre),
    CONSTRAINT fk_caja_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

INSERT INTO caja (sucursal_id, nombre, activa, creado_en, actualizado_en)
SELECT id, 'Caja 1', 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM sucursal;

-- ---------------------------------------------------------------------
-- Turnos de caja: apertura con fondo, cierre con arqueo
-- ---------------------------------------------------------------------
CREATE TABLE turno_caja (
    id                  BIGINT        NOT NULL AUTO_INCREMENT,
    caja_id             BIGINT        NOT NULL,
    sucursal_id         BIGINT        NOT NULL,
    estado              VARCHAR(8)    NOT NULL,
    fondo_inicial       DECIMAL(12,2) NOT NULL,
    abierto_por_id      BIGINT        NOT NULL,
    abierto_en          DATETIME(3)   NOT NULL,
    cerrado_por_id      BIGINT        NULL,
    cerrado_en          DATETIME(3)   NULL,
    efectivo_esperado   DECIMAL(12,2) NULL,
    efectivo_contado    DECIMAL(12,2) NULL,
    diferencia          DECIMAL(12,2) NULL,
    observaciones       VARCHAR(300)  NULL,
    CONSTRAINT pk_turno_caja PRIMARY KEY (id),
    CONSTRAINT ck_turno_estado CHECK (estado IN ('ABIERTO', 'CERRADO')),
    CONSTRAINT ck_turno_fondo CHECK (fondo_inicial >= 0),
    CONSTRAINT fk_turno_caja FOREIGN KEY (caja_id) REFERENCES caja (id),
    CONSTRAINT fk_turno_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_turno_abierto_por FOREIGN KEY (abierto_por_id) REFERENCES usuario (id),
    CONSTRAINT fk_turno_cerrado_por FOREIGN KEY (cerrado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_turno_caja_estado ON turno_caja (caja_id, estado);
CREATE INDEX ix_turno_sucursal_fecha ON turno_caja (sucursal_id, abierto_en);

-- ---------------------------------------------------------------------
-- Cobros. "monto" es lo que se aplica al pedido; en efectivo, "recibido"
-- es lo que entregó el cliente y "vuelto" la diferencia.
-- Un cobro no se borra: se anula (con motivo) y deja de sumar.
-- ---------------------------------------------------------------------
CREATE TABLE pago (
    id                  BIGINT        NOT NULL AUTO_INCREMENT,
    pedido_id           BIGINT        NOT NULL,
    turno_id            BIGINT        NOT NULL,
    medio               VARCHAR(14)   NOT NULL,
    monto               DECIMAL(12,2) NOT NULL,
    recibido            DECIMAL(12,2) NULL,
    vuelto              DECIMAL(12,2) NOT NULL DEFAULT 0,
    referencia          VARCHAR(60)   NULL,
    proveedor           VARCHAR(30)   NULL,
    estado              VARCHAR(10)   NOT NULL,
    clave_idempotencia  CHAR(36)      NULL,
    creado_por_id       BIGINT        NOT NULL,
    creado_en           DATETIME(3)   NOT NULL,
    anulado_por_id      BIGINT        NULL,
    anulado_en          DATETIME(3)   NULL,
    motivo_anulacion    VARCHAR(200)  NULL,
    CONSTRAINT pk_pago PRIMARY KEY (id),
    CONSTRAINT uq_pago_idempotencia UNIQUE (creado_por_id, clave_idempotencia),
    CONSTRAINT ck_pago_medio CHECK (medio IN ('EFECTIVO', 'DEBITO', 'CREDITO', 'TRANSFERENCIA', 'QR', 'NFC')),
    CONSTRAINT ck_pago_estado CHECK (estado IN ('APROBADO', 'ANULADO')),
    CONSTRAINT ck_pago_importes CHECK (monto > 0 AND vuelto >= 0 AND (recibido IS NULL OR recibido >= monto)),
    CONSTRAINT fk_pago_pedido FOREIGN KEY (pedido_id) REFERENCES pedido (id),
    CONSTRAINT fk_pago_turno FOREIGN KEY (turno_id) REFERENCES turno_caja (id),
    CONSTRAINT fk_pago_creado_por FOREIGN KEY (creado_por_id) REFERENCES usuario (id),
    CONSTRAINT fk_pago_anulado_por FOREIGN KEY (anulado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_pago_pedido ON pago (pedido_id);
CREATE INDEX ix_pago_turno ON pago (turno_id, estado);

-- ---------------------------------------------------------------------
-- Ingresos y egresos de efectivo que no son cobros (cambio, retiros, compras chicas)
-- ---------------------------------------------------------------------
CREATE TABLE movimiento_caja (
    id              BIGINT        NOT NULL AUTO_INCREMENT,
    turno_id        BIGINT        NOT NULL,
    tipo            VARCHAR(8)    NOT NULL,
    monto           DECIMAL(12,2) NOT NULL,
    motivo          VARCHAR(200)  NOT NULL,
    creado_por_id   BIGINT        NOT NULL,
    creado_en       DATETIME(3)   NOT NULL,
    CONSTRAINT pk_movimiento_caja PRIMARY KEY (id),
    CONSTRAINT ck_movimiento_tipo CHECK (tipo IN ('INGRESO', 'EGRESO')),
    CONSTRAINT ck_movimiento_monto CHECK (monto > 0),
    CONSTRAINT fk_movimiento_turno FOREIGN KEY (turno_id) REFERENCES turno_caja (id),
    CONSTRAINT fk_movimiento_creado_por FOREIGN KEY (creado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_movimiento_turno ON movimiento_caja (turno_id);

-- #####################################################################
-- V009__inventario_y_compras
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee — Migración V009: inventario, recetas y compras
--
-- Insumos: lo que se compra y se gasta (café, leche, vasos, medialunas…),
--   en gramos, mililitros o unidades. La existencia es por sucursal y se
--   mueve SOLO con movimientos (compra, venta, merma, ajuste): cada uno
--   queda registrado con quién, cuándo, por qué y con cuánto quedó.
-- Recetas: cuánto insumo lleva cada tamaño de cada producto. Una opción
--   (complemento) puede sumar insumos (un shot extra: +9 g de café) o
--   reemplazar uno de la receta (leche de avena en lugar de leche entera,
--   en la misma cantidad).
-- Se descuenta solo: al entregar o cerrar un pedido (venta) y cuando barra
--   o cocina desechan un producto para rehacerlo (merma).
-- Lotes: cada ingreso con fecha de vencimiento; las salidas se toman del
--   que vence primero, para avisar lo que está por vencer.
-- Compras: las inicia quien gestiona compras (gerentes) y las aprueba el
--   encargado de la sucursal antes de enviarlas al proveedor.
-- =====================================================================

-- ---------------------------------------------------------------------
-- Permisos. El encargado aprueba las compras de su sucursal (y deja de
-- iniciarlas: lo hacen los gerentes). Quien puede iniciar compras no puede
-- aprobarlas (lo controla el servidor), así la aprobación es siempre del
-- encargado. El gerente conserva "compras.aprobar" solo para seguir
-- abarcando los permisos del encargado (regla de jerarquía de cuentas).
-- ---------------------------------------------------------------------
INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo = 'ENCARGADO' AND p.codigo IN ('compras.aprobar', 'inventario.ajustar')
  AND NOT EXISTS (SELECT 1 FROM rol_permiso rp WHERE rp.rol_id = r.id AND rp.permiso_id = p.id);

DELETE rp FROM rol_permiso rp
JOIN rol r ON r.id = rp.rol_id JOIN permiso p ON p.id = rp.permiso_id
WHERE r.codigo = 'ENCARGADO' AND p.codigo = 'compras.gestionar';

-- Barista y cocinero ya ven el inventario; ahora también registran mermas.
INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo IN ('BARISTA', 'COCINERO') AND p.codigo = 'inventario.gestionar'
  AND NOT EXISTS (SELECT 1 FROM rol_permiso rp WHERE rp.rol_id = r.id AND rp.permiso_id = p.id);

-- ---------------------------------------------------------------------
-- Insumos
-- ---------------------------------------------------------------------
CREATE TABLE insumo (
    id              BIGINT         NOT NULL AUTO_INCREMENT,
    nombre          VARCHAR(80)    NOT NULL,
    categoria       VARCHAR(40)    NOT NULL,
    unidad          VARCHAR(8)     NOT NULL,
    costo_unitario  DECIMAL(12,4)  NULL,
    activo          TINYINT(1)     NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)    NOT NULL,
    actualizado_en  DATETIME(3)    NOT NULL,
    CONSTRAINT pk_insumo PRIMARY KEY (id),
    CONSTRAINT uq_insumo_nombre UNIQUE (nombre),
    CONSTRAINT ck_insumo_unidad CHECK (unidad IN ('G', 'ML', 'UNIDAD')),
    CONSTRAINT ck_insumo_costo CHECK (costo_unitario IS NULL OR costo_unitario >= 0)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Existencia por sucursal (puede quedar negativa si se vende sin haber cargado
-- el stock: se muestra como alerta para corregirla con un conteo).
CREATE TABLE existencia (
    sucursal_id     BIGINT         NOT NULL,
    insumo_id       BIGINT         NOT NULL,
    cantidad        DECIMAL(14,3)  NOT NULL DEFAULT 0,
    minimo          DECIMAL(14,3)  NOT NULL DEFAULT 0,
    actualizado_en  DATETIME(3)    NOT NULL,
    CONSTRAINT pk_existencia PRIMARY KEY (sucursal_id, insumo_id),
    CONSTRAINT ck_existencia_minimo CHECK (minimo >= 0),
    CONSTRAINT fk_existencia_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_existencia_insumo FOREIGN KEY (insumo_id) REFERENCES insumo (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Recetas
-- ---------------------------------------------------------------------
CREATE TABLE receta_variante (
    variante_id  BIGINT         NOT NULL,
    insumo_id    BIGINT         NOT NULL,
    cantidad     DECIMAL(12,3)  NOT NULL,
    CONSTRAINT pk_receta_variante PRIMARY KEY (variante_id, insumo_id),
    CONSTRAINT ck_receta_variante_cantidad CHECK (cantidad > 0),
    CONSTRAINT fk_receta_variante_variante FOREIGN KEY (variante_id) REFERENCES producto_variante (id),
    CONSTRAINT fk_receta_variante_insumo FOREIGN KEY (insumo_id) REFERENCES insumo (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Si "reemplaza_insumo_id" tiene valor, la opción cambia ese insumo de la receta por
-- "insumo_id" en la misma cantidad (y "cantidad" no se usa). Si no, suma "cantidad".
CREATE TABLE receta_complemento (
    complemento_id       BIGINT         NOT NULL,
    insumo_id            BIGINT         NOT NULL,
    cantidad             DECIMAL(12,3)  NOT NULL DEFAULT 0,
    reemplaza_insumo_id  BIGINT         NULL,
    CONSTRAINT pk_receta_complemento PRIMARY KEY (complemento_id, insumo_id),
    CONSTRAINT ck_receta_complemento CHECK (cantidad >= 0 AND (reemplaza_insumo_id IS NOT NULL OR cantidad > 0)),
    CONSTRAINT fk_receta_complemento_complemento FOREIGN KEY (complemento_id) REFERENCES complemento (id),
    CONSTRAINT fk_receta_complemento_insumo FOREIGN KEY (insumo_id) REFERENCES insumo (id),
    CONSTRAINT fk_receta_complemento_reemplaza FOREIGN KEY (reemplaza_insumo_id) REFERENCES insumo (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Para no descontar dos veces un mismo producto vendido.
ALTER TABLE pedido_item ADD COLUMN stock_descontado TINYINT(1) NOT NULL DEFAULT 0 AFTER entregado_en;
ALTER TABLE pedido_item ADD COLUMN desechos INT NOT NULL DEFAULT 0 AFTER stock_descontado;

-- ---------------------------------------------------------------------
-- Proveedores y órdenes de compra
-- ---------------------------------------------------------------------
CREATE TABLE proveedor (
    id              BIGINT        NOT NULL AUTO_INCREMENT,
    nombre          VARCHAR(100)  NOT NULL,
    cuit            VARCHAR(13)   NULL,
    contacto        VARCHAR(80)   NULL,
    telefono        VARCHAR(30)   NULL,
    email           VARCHAR(254)  NULL,
    notas           VARCHAR(300)  NULL,
    activo          TINYINT(1)    NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)   NOT NULL,
    actualizado_en  DATETIME(3)   NOT NULL,
    CONSTRAINT pk_proveedor PRIMARY KEY (id),
    CONSTRAINT uq_proveedor_nombre UNIQUE (nombre)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Estados: BORRADOR -> PENDIENTE (de aprobación) -> APROBADA -> RECIBIDA_PARCIAL -> RECIBIDA
--          PENDIENTE -> RECHAZADA (vuelve a BORRADOR para corregirla); CANCELADA desde
--          cualquier estado sin recepciones.
CREATE TABLE orden_compra (
    id                 BIGINT         NOT NULL AUTO_INCREMENT,
    sucursal_id        BIGINT         NOT NULL,
    proveedor_id       BIGINT         NOT NULL,
    estado             VARCHAR(16)    NOT NULL,
    notas              VARCHAR(300)   NULL,
    total_estimado     DECIMAL(14,2)  NOT NULL DEFAULT 0,
    creado_por_id      BIGINT         NOT NULL,
    creado_en          DATETIME(3)    NOT NULL,
    enviada_en         DATETIME(3)    NULL,
    aprobado_por_id    BIGINT         NULL,
    aprobado_en        DATETIME(3)    NULL,
    motivo_rechazo     VARCHAR(200)   NULL,
    actualizado_en     DATETIME(3)    NOT NULL,
    CONSTRAINT pk_orden_compra PRIMARY KEY (id),
    CONSTRAINT ck_orden_estado CHECK (estado IN ('BORRADOR', 'PENDIENTE', 'APROBADA', 'RECHAZADA', 'RECIBIDA_PARCIAL', 'RECIBIDA', 'CANCELADA')),
    CONSTRAINT fk_orden_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_orden_proveedor FOREIGN KEY (proveedor_id) REFERENCES proveedor (id),
    CONSTRAINT fk_orden_creado_por FOREIGN KEY (creado_por_id) REFERENCES usuario (id),
    CONSTRAINT fk_orden_aprobado_por FOREIGN KEY (aprobado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_orden_sucursal_estado ON orden_compra (sucursal_id, estado);

CREATE TABLE orden_compra_linea (
    id                BIGINT         NOT NULL AUTO_INCREMENT,
    orden_id          BIGINT         NOT NULL,
    insumo_id         BIGINT         NOT NULL,
    cantidad          DECIMAL(14,3)  NOT NULL,
    precio_unitario   DECIMAL(12,4)  NOT NULL DEFAULT 0,
    recibido          DECIMAL(14,3)  NOT NULL DEFAULT 0,
    CONSTRAINT pk_orden_compra_linea PRIMARY KEY (id),
    CONSTRAINT uq_orden_linea_insumo UNIQUE (orden_id, insumo_id),
    CONSTRAINT ck_orden_linea CHECK (cantidad > 0 AND precio_unitario >= 0 AND recibido >= 0),
    CONSTRAINT fk_orden_linea_orden FOREIGN KEY (orden_id) REFERENCES orden_compra (id),
    CONSTRAINT fk_orden_linea_insumo FOREIGN KEY (insumo_id) REFERENCES insumo (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Lotes (para vencimientos) y movimientos (inmutables)
-- ---------------------------------------------------------------------
CREATE TABLE lote_insumo (
    id                BIGINT         NOT NULL AUTO_INCREMENT,
    sucursal_id       BIGINT         NOT NULL,
    insumo_id         BIGINT         NOT NULL,
    orden_id          BIGINT         NULL,
    cantidad_inicial  DECIMAL(14,3)  NOT NULL,
    restante          DECIMAL(14,3)  NOT NULL,
    vence_en          DATE           NULL,
    creado_en         DATETIME(3)    NOT NULL,
    CONSTRAINT pk_lote_insumo PRIMARY KEY (id),
    CONSTRAINT ck_lote CHECK (cantidad_inicial > 0 AND restante >= 0),
    CONSTRAINT fk_lote_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_lote_insumo FOREIGN KEY (insumo_id) REFERENCES insumo (id),
    CONSTRAINT fk_lote_orden FOREIGN KEY (orden_id) REFERENCES orden_compra (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_lote_sucursal_insumo ON lote_insumo (sucursal_id, insumo_id, restante);

CREATE TABLE movimiento_inventario (
    id                  BIGINT         NOT NULL AUTO_INCREMENT,
    sucursal_id         BIGINT         NOT NULL,
    insumo_id           BIGINT         NOT NULL,
    tipo                VARCHAR(8)     NOT NULL,
    cantidad            DECIMAL(14,3)  NOT NULL,
    existencia_despues  DECIMAL(14,3)  NOT NULL,
    costo_unitario      DECIMAL(12,4)  NULL,
    pedido_id           BIGINT         NULL,
    item_id             BIGINT         NULL,
    orden_id            BIGINT         NULL,
    motivo              VARCHAR(200)   NULL,
    usuario_id          BIGINT         NULL,
    creado_en           DATETIME(3)    NOT NULL,
    CONSTRAINT pk_movimiento_inventario PRIMARY KEY (id),
    CONSTRAINT ck_movimiento_inv_tipo CHECK (tipo IN ('COMPRA', 'VENTA', 'MERMA', 'AJUSTE')),
    CONSTRAINT ck_movimiento_inv_cantidad CHECK (cantidad <> 0),
    CONSTRAINT fk_movimiento_inv_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_movimiento_inv_insumo FOREIGN KEY (insumo_id) REFERENCES insumo (id),
    CONSTRAINT fk_movimiento_inv_pedido FOREIGN KEY (pedido_id) REFERENCES pedido (id),
    CONSTRAINT fk_movimiento_inv_item FOREIGN KEY (item_id) REFERENCES pedido_item (id),
    CONSTRAINT fk_movimiento_inv_orden FOREIGN KEY (orden_id) REFERENCES orden_compra (id),
    CONSTRAINT fk_movimiento_inv_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_movimiento_inv_sucursal_fecha ON movimiento_inventario (sucursal_id, creado_en);
CREATE INDEX ix_movimiento_inv_insumo_fecha ON movimiento_inventario (sucursal_id, insumo_id, creado_en);

-- #####################################################################
-- V010__insumos_y_recetas_de_ejemplo
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee — Migración V010: insumos, recetas y stock de ejemplo
--
-- Datos de PRUEBA, como la carta de ejemplo: insumos con un costo
-- orientativo, la receta de cada tamaño de la carta, lo que suma o
-- reemplaza cada opción (leche de avena en lugar de entera, shot extra…)
-- y un stock de ejemplo en la casa central (cargado como ajuste, para que
-- quede en los movimientos). Todo se corrige desde la app: el stock real
-- se carga con un conteo en Gestión > Inventario.
-- Si un producto o una opción de la carta ya no existe, su receta se saltea.
-- =====================================================================

INSERT INTO insumo (nombre, categoria, unidad, costo_unitario, activo, creado_en, actualizado_en) VALUES
('Café en grano (blend de la casa)', 'Café y té', 'G', 32, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Té en hebras', 'Café y té', 'G', 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Concentrado de chai', 'Café y té', 'ML', 9, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Matcha', 'Café y té', 'G', 180, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Leche entera', 'Lácteos y bebidas vegetales', 'ML', 1.6, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Leche descremada', 'Lácteos y bebidas vegetales', 'ML', 1.7, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Leche deslactosada', 'Lácteos y bebidas vegetales', 'ML', 1.9, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Bebida de almendras', 'Lácteos y bebidas vegetales', 'ML', 5.5, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Bebida de avena', 'Lácteos y bebidas vegetales', 'ML', 4.8, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Bebida de coco', 'Lácteos y bebidas vegetales', 'ML', 5.8, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Crema de leche', 'Lácteos y bebidas vegetales', 'ML', 6, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Yogur natural', 'Lácteos y bebidas vegetales', 'G', 4, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Queso en fetas', 'Fiambres y quesos', 'G', 14, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Jamón cocido', 'Fiambres y quesos', 'G', 16, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Cacao amargo', 'Almacén', 'G', 22, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Chocolate para taza', 'Almacén', 'G', 18, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Barra de chocolate (submarino)', 'Almacén', 'UNIDAD', 650, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Chips de chocolate blanco', 'Almacén', 'G', 25, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Jarabe de vainilla', 'Jarabes y salsas', 'ML', 9, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Jarabe de caramelo', 'Jarabes y salsas', 'ML', 9, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Jarabe de avellanas', 'Jarabes y salsas', 'ML', 9, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Jarabe de lavanda', 'Jarabes y salsas', 'ML', 11, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Salsa de caramelo', 'Jarabes y salsas', 'ML', 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Azúcar (sobre)', 'Endulzantes', 'UNIDAD', 25, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Azúcar mascabo (sobre)', 'Endulzantes', 'UNIDAD', 40, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Edulcorante (sobre)', 'Endulzantes', 'UNIDAD', 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Miel', 'Endulzantes', 'G', 12, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Canela molida', 'Almacén', 'G', 30, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Hielo', 'Almacén', 'G', 0.4, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Limón', 'Frutas y verduras', 'UNIDAD', 250, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Menta fresca', 'Frutas y verduras', 'G', 20, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Jengibre', 'Frutas y verduras', 'G', 8, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Frutas de estación', 'Frutas y verduras', 'G', 6, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Naranjas para jugo (jugo)', 'Frutas y verduras', 'ML', 3.5, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Palta', 'Frutas y verduras', 'G', 12, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Tomate', 'Frutas y verduras', 'G', 4, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Hojas verdes', 'Frutas y verduras', 'G', 10, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Huevo', 'Almacén', 'UNIDAD', 220, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Semillas mix', 'Almacén', 'G', 15, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Granola', 'Almacén', 'G', 12, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Pechuga de pollo', 'Carnes', 'G', 9, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Aderezo de yogur', 'Almacén', 'ML', 7, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Pan de molde blanco (rebanada)', 'Panificados', 'UNIDAD', 90, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Pan integral (rebanada)', 'Panificados', 'UNIDAD', 100, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Pan de masa madre (rebanada)', 'Panificados', 'UNIDAD', 250, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Pan sin TACC (rebanada)', 'Panificados', 'UNIDAD', 420, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Tortilla de trigo', 'Panificados', 'UNIDAD', 350, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Croissant', 'Panificados', 'UNIDAD', 900, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Medialuna de manteca', 'Pastelería', 'UNIDAD', 450, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Alfajor de maicena', 'Pastelería', 'UNIDAD', 700, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Cookie Doble Cabeza', 'Pastelería', 'UNIDAD', 800, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Brownie con nueces (porción)', 'Pastelería', 'UNIDAD', 1100, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Budín de limón (porción)', 'Pastelería', 'UNIDAD', 900, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Cheesecake de frutos rojos (porción)', 'Pastelería', 'UNIDAD', 2000, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Carrot cake (porción)', 'Pastelería', 'UNIDAD', 1900, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Torta del día (porción)', 'Pastelería', 'UNIDAD', 1600, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Agua mineral 500 ml', 'Bebidas', 'UNIDAD', 700, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));

INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 9 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Espresso' AND pv.nombre = 'Simple' UNION ALL
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Espresso' AND pv.nombre = 'Doble';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Americano' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 9 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Cortado' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 40 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Cortado' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 9 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Café con leche' AND pv.nombre = 'Pequeño' UNION ALL
SELECT pv.id, i.id, 120 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Café con leche' AND pv.nombre = 'Pequeño' UNION ALL
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Café con leche' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 180 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Café con leche' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Café con leche' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 250 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Café con leche' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Capuccino' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 180 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Capuccino' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Cacao amargo' WHERE p.nombre = 'Capuccino' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Capuccino' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 250 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Capuccino' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 2 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Cacao amargo' WHERE p.nombre = 'Capuccino' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 27 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Latte' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 280 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Latte' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Flat white' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 150 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Flat white' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Mocaccino' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 180 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Mocaccino' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 20 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Chocolate para taza' WHERE p.nombre = 'Mocaccino' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Mocaccino' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 240 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Mocaccino' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 30 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Chocolate para taza' WHERE p.nombre = 'Mocaccino' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Bon Latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Bon Latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 15 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jarabe de vainilla' WHERE p.nombre = 'Bon Latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 30 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Crema de leche' WHERE p.nombre = 'Bon Latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 5 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Chips de chocolate blanco' WHERE p.nombre = 'Bon Latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 27 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Bon Latte' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 280 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Bon Latte' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 20 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jarabe de vainilla' WHERE p.nombre = 'Bon Latte' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 40 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Crema de leche' WHERE p.nombre = 'Bon Latte' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 8 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Chips de chocolate blanco' WHERE p.nombre = 'Bon Latte' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Bun Black' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 3 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Cacao amargo' WHERE p.nombre = 'Bun Black' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Latte Lila' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Latte Lila' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 15 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jarabe de lavanda' WHERE p.nombre = 'Latte Lila' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 27 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Latte Lila' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 280 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Latte Lila' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 20 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jarabe de lavanda' WHERE p.nombre = 'Latte Lila' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Caramel macchiato' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Caramel macchiato' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 10 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jarabe de vainilla' WHERE p.nombre = 'Caramel macchiato' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 15 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Salsa de caramelo' WHERE p.nombre = 'Caramel macchiato' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 27 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Caramel macchiato' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 280 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Caramel macchiato' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 15 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jarabe de vainilla' WHERE p.nombre = 'Caramel macchiato' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 20 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Salsa de caramelo' WHERE p.nombre = 'Caramel macchiato' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 3 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Té en hebras' WHERE p.nombre = 'Té en hebras' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 60 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Concentrado de chai' WHERE p.nombre = 'Chai latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 150 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Chai latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 80 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Concentrado de chai' WHERE p.nombre = 'Chai latte' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Chai latte' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 3 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Matcha' WHERE p.nombre = 'Matcha latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Matcha latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 4 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Matcha' WHERE p.nombre = 'Matcha latte' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 280 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Matcha latte' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 250 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Submarino' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Barra de chocolate (submarino)' WHERE p.nombre = 'Submarino' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 35 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Chocolate para taza' WHERE p.nombre = 'Chocolate caliente' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Chocolate caliente' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 45 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Chocolate para taza' WHERE p.nombre = 'Chocolate caliente' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 280 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Chocolate caliente' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Iced latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 180 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Iced latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 120 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Hielo' WHERE p.nombre = 'Iced latte' AND pv.nombre = 'Mediano' UNION ALL
SELECT pv.id, i.id, 27 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Iced latte' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 250 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Iced latte' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 150 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Hielo' WHERE p.nombre = 'Iced latte' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 20 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Cold brew' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 120 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Hielo' WHERE p.nombre = 'Cold brew' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Frappé de caramelo' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Frappé de caramelo' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Hielo' WHERE p.nombre = 'Frappé de caramelo' AND pv.nombre = 'Grande' UNION ALL
SELECT pv.id, i.id, 30 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Salsa de caramelo' WHERE p.nombre = 'Frappé de caramelo' AND pv.nombre = 'Grande';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Limón' WHERE p.nombre = 'Limonada' AND pv.nombre = 'Vaso' UNION ALL
SELECT pv.id, i.id, 3 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Menta fresca' WHERE p.nombre = 'Limonada' AND pv.nombre = 'Vaso' UNION ALL
SELECT pv.id, i.id, 2 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jengibre' WHERE p.nombre = 'Limonada' AND pv.nombre = 'Vaso' UNION ALL
SELECT pv.id, i.id, 100 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Hielo' WHERE p.nombre = 'Limonada' AND pv.nombre = 'Vaso' UNION ALL
SELECT pv.id, i.id, 4 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Limón' WHERE p.nombre = 'Limonada' AND pv.nombre = 'Jarra' UNION ALL
SELECT pv.id, i.id, 10 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Menta fresca' WHERE p.nombre = 'Limonada' AND pv.nombre = 'Jarra' UNION ALL
SELECT pv.id, i.id, 8 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jengibre' WHERE p.nombre = 'Limonada' AND pv.nombre = 'Jarra' UNION ALL
SELECT pv.id, i.id, 300 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Hielo' WHERE p.nombre = 'Limonada' AND pv.nombre = 'Jarra';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Frutas de estación' WHERE p.nombre = 'Licuado de frutas' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Agua mineral 500 ml' WHERE p.nombre = 'Agua mineral' AND pv.nombre = '500 ml';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Medialuna de manteca' WHERE p.nombre = 'Medialuna de manteca' AND pv.nombre = 'Unidad';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Medialuna de manteca' WHERE p.nombre = 'Medialuna de jamón y queso' AND pv.nombre = 'Unidad' UNION ALL
SELECT pv.id, i.id, 20 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jamón cocido' WHERE p.nombre = 'Medialuna de jamón y queso' AND pv.nombre = 'Unidad' UNION ALL
SELECT pv.id, i.id, 20 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Queso en fetas' WHERE p.nombre = 'Medialuna de jamón y queso' AND pv.nombre = 'Unidad';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Alfajor de maicena' WHERE p.nombre = 'Alfajor de maicena' AND pv.nombre = 'Unidad';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Cookie Doble Cabeza' WHERE p.nombre = 'Cookie Doble Cabeza' AND pv.nombre = 'Unidad';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Brownie con nueces (porción)' WHERE p.nombre = 'Brownie con nueces' AND pv.nombre = 'Porción';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Budín de limón (porción)' WHERE p.nombre = 'Budín de limón' AND pv.nombre = 'Porción';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Cheesecake de frutos rojos (porción)' WHERE p.nombre = 'Cheesecake de frutos rojos' AND pv.nombre = 'Porción';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Carrot cake (porción)' WHERE p.nombre = 'Carrot cake' AND pv.nombre = 'Porción';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 2 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Pan de molde blanco (rebanada)' WHERE p.nombre = 'Tostado de jamón y queso' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 40 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jamón cocido' WHERE p.nombre = 'Tostado de jamón y queso' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 40 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Queso en fetas' WHERE p.nombre = 'Tostado de jamón y queso' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 2 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Pan de molde blanco (rebanada)' WHERE p.nombre = 'Avocado toast' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 80 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Palta' WHERE p.nombre = 'Avocado toast' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Huevo' WHERE p.nombre = 'Avocado toast' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 5 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Semillas mix' WHERE p.nombre = 'Avocado toast' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Croissant' WHERE p.nombre = 'Croissant de jamón y queso' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 30 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Jamón cocido' WHERE p.nombre = 'Croissant de jamón y queso' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 30 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Queso en fetas' WHERE p.nombre = 'Croissant de jamón y queso' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Tortilla de trigo' WHERE p.nombre = 'Wrap de pollo' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 120 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Pechuga de pollo' WHERE p.nombre = 'Wrap de pollo' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 30 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Hojas verdes' WHERE p.nombre = 'Wrap de pollo' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 30 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Aderezo de yogur' WHERE p.nombre = 'Wrap de pollo' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 200 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Yogur natural' WHERE p.nombre = 'Bowl de yogur y granola' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 50 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Granola' WHERE p.nombre = 'Bowl de yogur y granola' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 80 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Frutas de estación' WHERE p.nombre = 'Bowl de yogur y granola' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 15 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Miel' WHERE p.nombre = 'Bowl de yogur y granola' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Desayuno Bon&Bun' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 180 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Desayuno Bon&Bun' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 2 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Medialuna de manteca' WHERE p.nombre = 'Desayuno Bon&Bun' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 250 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Naranjas para jugo (jugo)' WHERE p.nombre = 'Desayuno Bon&Bun' AND pv.nombre = 'Único';
INSERT INTO receta_variante (variante_id, insumo_id, cantidad)
SELECT pv.id, i.id, 18 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE p.nombre = 'Merienda Bun' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 180 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Leche entera' WHERE p.nombre = 'Merienda Bun' AND pv.nombre = 'Único' UNION ALL
SELECT pv.id, i.id, 1 FROM producto_variante pv JOIN producto p ON p.id = pv.producto_id JOIN insumo i ON i.nombre = 'Torta del día (porción)' WHERE p.nombre = 'Merienda Bun' AND pv.nombre = 'Único';

INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 0, (SELECT id FROM insumo WHERE nombre = 'Leche entera') FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Leche descremada' WHERE g.nombre = 'Leche' AND co.nombre = 'Descremada';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 0, (SELECT id FROM insumo WHERE nombre = 'Leche entera') FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Leche deslactosada' WHERE g.nombre = 'Leche' AND co.nombre = 'Deslactosada';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 0, (SELECT id FROM insumo WHERE nombre = 'Leche entera') FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Bebida de almendras' WHERE g.nombre = 'Leche' AND co.nombre = 'Almendras';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 0, (SELECT id FROM insumo WHERE nombre = 'Leche entera') FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Bebida de avena' WHERE g.nombre = 'Leche' AND co.nombre = 'Avena';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 0, (SELECT id FROM insumo WHERE nombre = 'Leche entera') FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Bebida de coco' WHERE g.nombre = 'Leche' AND co.nombre = 'Coco';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 1, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Azúcar (sobre)' WHERE g.nombre = 'Endulzante' AND co.nombre = 'Azúcar';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 1, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Azúcar mascabo (sobre)' WHERE g.nombre = 'Endulzante' AND co.nombre = 'Azúcar mascabo';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 1, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Edulcorante (sobre)' WHERE g.nombre = 'Endulzante' AND co.nombre = 'Edulcorante';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 15, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Miel' WHERE g.nombre = 'Endulzante' AND co.nombre = 'Miel';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 9, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE g.nombre = 'Extras' AND co.nombre = 'Shot extra de espresso';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 30, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Crema de leche' WHERE g.nombre = 'Extras' AND co.nombre = 'Crema batida';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 15, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Jarabe de vainilla' WHERE g.nombre = 'Extras' AND co.nombre = 'Jarabe de vainilla';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 15, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Jarabe de caramelo' WHERE g.nombre = 'Extras' AND co.nombre = 'Jarabe de caramelo';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 15, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Jarabe de avellanas' WHERE g.nombre = 'Extras' AND co.nombre = 'Jarabe de avellanas';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 1, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Canela molida' WHERE g.nombre = 'Extras' AND co.nombre = 'Canela';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 0, (SELECT id FROM insumo WHERE nombre = 'Pan de molde blanco (rebanada)') FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Pan integral (rebanada)' WHERE g.nombre = 'Pan' AND co.nombre = 'Pan integral';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 0, (SELECT id FROM insumo WHERE nombre = 'Pan de molde blanco (rebanada)') FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Pan de masa madre (rebanada)' WHERE g.nombre = 'Pan' AND co.nombre = 'Pan de masa madre';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 0, (SELECT id FROM insumo WHERE nombre = 'Pan de molde blanco (rebanada)') FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Pan sin TACC (rebanada)' WHERE g.nombre = 'Pan' AND co.nombre = 'Pan sin TACC';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 1, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Huevo' WHERE g.nombre = 'Agregados' AND co.nombre = 'Huevo';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 60, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Palta' WHERE g.nombre = 'Agregados' AND co.nombre = 'Palta';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 40, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Tomate' WHERE g.nombre = 'Agregados' AND co.nombre = 'Tomate';
INSERT INTO receta_complemento (complemento_id, insumo_id, cantidad, reemplaza_insumo_id)
SELECT co.id, i.id, 30, NULL FROM complemento co JOIN grupo_complemento g ON g.id = co.grupo_id JOIN insumo i ON i.nombre = 'Queso en fetas' WHERE g.nombre = 'Agregados' AND co.nombre = 'Queso extra';

-- Stock de ejemplo y mínimos en la casa central.
INSERT INTO existencia (sucursal_id, insumo_id, cantidad, minimo, actualizado_en)
SELECT s.id, i.id, 6000, 2000, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Café en grano (blend de la casa)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 800, 200, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Té en hebras' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 3000, 1000, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Concentrado de chai' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 300, 100, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Matcha' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 30000, 10000, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Leche entera' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 8000, 3000, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Leche descremada' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 6000, 2000, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Leche deslactosada' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 4000, 1500, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Bebida de almendras' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 4000, 1500, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Bebida de avena' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 3000, 1000, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Bebida de coco' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 2000, 700, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Crema de leche' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 3000, 1000, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Yogur natural' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 2500, 800, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Queso en fetas' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 2500, 800, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Jamón cocido' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 1000, 300, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Cacao amargo' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 2000, 600, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Chocolate para taza' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 40, 15, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Barra de chocolate (submarino)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 500, 150, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Chips de chocolate blanco' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 1500, 500, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Jarabe de vainilla' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 1500, 500, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Jarabe de caramelo' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 1000, 400, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Jarabe de avellanas' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 1000, 400, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Jarabe de lavanda' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 1500, 500, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Salsa de caramelo' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 600, 200, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Azúcar (sobre)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 300, 100, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Azúcar mascabo (sobre)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 400, 150, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Edulcorante (sobre)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 1500, 500, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Miel' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 200, 50, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Canela molida' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 20000, 6000, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Hielo' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 40, 15, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Limón' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 300, 100, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Menta fresca' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 400, 100, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Jengibre' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 5000, 1500, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Frutas de estación' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 6000, 2000, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Naranjas para jugo (jugo)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 2000, 600, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Palta' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 2000, 600, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Tomate' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 1000, 300, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Hojas verdes' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 120, 36, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Huevo' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 500, 150, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Semillas mix' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 2000, 600, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Granola' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 3000, 1000, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Pechuga de pollo' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 1000, 300, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Aderezo de yogur' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 120, 40, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Pan de molde blanco (rebanada)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 80, 24, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Pan integral (rebanada)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 60, 20, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Pan de masa madre (rebanada)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 30, 10, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Pan sin TACC (rebanada)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 40, 12, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Tortilla de trigo' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 30, 10, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Croissant' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 72, 24, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Medialuna de manteca' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 40, 12, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Alfajor de maicena' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 30, 10, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Cookie Doble Cabeza' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 24, 8, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Brownie con nueces (porción)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 24, 8, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Budín de limón (porción)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 16, 6, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Cheesecake de frutos rojos (porción)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 16, 6, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Carrot cake (porción)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 16, 6, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Torta del día (porción)' WHERE s.codigo = 'CENTRAL' UNION ALL
SELECT s.id, i.id, 48, 24, UTC_TIMESTAMP(3) FROM sucursal s JOIN insumo i ON i.nombre = 'Agua mineral 500 ml' WHERE s.codigo = 'CENTRAL';

INSERT INTO lote_insumo (sucursal_id, insumo_id, orden_id, cantidad_inicial, restante, vence_en, creado_en)
SELECT e.sucursal_id, e.insumo_id, NULL, e.cantidad, e.cantidad, NULL, UTC_TIMESTAMP(3) FROM existencia e WHERE e.cantidad > 0;

INSERT INTO movimiento_inventario (sucursal_id, insumo_id, tipo, cantidad, existencia_despues, costo_unitario, motivo, creado_en)
SELECT e.sucursal_id, e.insumo_id, 'AJUSTE', e.cantidad, e.cantidad, i.costo_unitario, 'Stock de ejemplo (V010)', UTC_TIMESTAMP(3)
FROM existencia e JOIN insumo i ON i.id = e.insumo_id WHERE e.cantidad > 0;

-- #####################################################################
-- V011__fidelizacion
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee — Migración V011: fidelización
--
-- Puntos: cada $ 140 gastados (sin el envío y con los descuentos ya
--   aplicados) suman 1 punto. Se suman con pedidos de la app (retiro o
--   delivery propio) y en el local cuando el cliente muestra su tarjeta
--   (QR o código) en la caja o al mozo. Nunca con pedidos de PedidosYa,
--   Rappi u otras plataformas.
-- Vencimiento: cada acreditación vence a los 6 meses. Al canjear se usan
--   primero los puntos que vencen antes.
-- Movimientos de puntos: solo inserción (ganados, canje, vencidos,
--   devolución, regalo de cumpleaños, ajuste), con el saldo que quedó.
-- Recompensas: productos de la carta, descuentos o objetos de colección
--   (sticker, libreta, peluche…). Algunas son solo para clientes premium
--   y algunas se pueden elegir como regalo de cumpleaños.
-- Canjear da un cupón con código: se usa en la caja o al pedir por la app.
-- Niveles: cliente con puntos y cliente premium (tarjeta de cliente
--   recurrente). Premium se gana solo con compras frecuentes y también lo
--   puede dar o quitar el encargado o el gerente.
-- Cumpleaños: una vez por año, cerca de la fecha, el cliente elige su
--   regalo: una de las recompensas marcadas para cumpleaños o puntos.
-- Todo lo configurable está en programa_fidelizacion (sin tocar código).
-- =====================================================================

-- ---------------------------------------------------------------------
-- Permisos
-- ---------------------------------------------------------------------
INSERT INTO permiso (codigo, modulo, nombre, descripcion, orden) VALUES
('fidelizacion.atender', 'fidelizacion', 'Atender clientes del programa', 'Identificar al cliente en un pedido, aplicar cupones y entregar objetos canjeados.', 1405),
('fidelizacion.premium', 'fidelizacion', 'Dar o quitar premium',          'Otorgar o quitar la tarjeta de cliente premium.', 1408);

INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE (r.codigo IN ('MOZO', 'CAJERO') AND p.codigo = 'fidelizacion.atender')
   OR (r.codigo IN ('ENCARGADO', 'GERENTE', 'ADMIN', 'SUPERADMIN') AND p.codigo IN ('fidelizacion.atender', 'fidelizacion.premium'));

-- ---------------------------------------------------------------------
-- Reglas del programa (una sola fila)
-- ---------------------------------------------------------------------
CREATE TABLE programa_fidelizacion (
    id                  TINYINT        NOT NULL,
    pesos_por_punto     DECIMAL(10,2)  NOT NULL,
    meses_vigencia      INT            NOT NULL,
    premium_compras     INT            NOT NULL,
    premium_dias        INT            NOT NULL,
    premium_meses       INT            NOT NULL,
    cumpleanos_puntos   INT            NOT NULL,
    cumpleanos_dias     INT            NOT NULL,
    cupon_dias          INT            NOT NULL,
    activo              TINYINT(1)     NOT NULL DEFAULT 1,
    actualizado_en      DATETIME(3)    NOT NULL,
    actualizado_por_id  BIGINT         NULL,
    CONSTRAINT pk_programa_fidelizacion PRIMARY KEY (id),
    CONSTRAINT ck_programa_unico CHECK (id = 1),
    CONSTRAINT ck_programa_valores CHECK (pesos_por_punto > 0 AND meses_vigencia BETWEEN 1 AND 60 AND premium_compras >= 1
        AND premium_dias BETWEEN 1 AND 365 AND premium_meses BETWEEN 1 AND 60 AND cumpleanos_puntos >= 0
        AND cumpleanos_dias BETWEEN 0 AND 31 AND cupon_dias BETWEEN 1 AND 365),
    CONSTRAINT fk_programa_usuario FOREIGN KEY (actualizado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- $ 140 = 1 punto; vencen a los 6 meses; premium con 8 compras en 60 días (dura 12 meses);
-- cumpleaños: 100 puntos de regalo o una recompensa, desde 7 días antes hasta 7 después;
-- los cupones valen 30 días.
INSERT INTO programa_fidelizacion (id, pesos_por_punto, meses_vigencia, premium_compras, premium_dias, premium_meses,
    cumpleanos_puntos, cumpleanos_dias, cupon_dias, activo, actualizado_en)
VALUES (1, 140.00, 6, 8, 60, 12, 100, 7, 30, 1, UTC_TIMESTAMP(3));

-- ---------------------------------------------------------------------
-- Cuenta del cliente: código de la tarjeta (va en el QR) y nivel.
-- Premium vigente: premium_desde con fecha y premium_hasta vacío (sin
-- vencimiento) o desde hoy en adelante.
-- ---------------------------------------------------------------------
CREATE TABLE cuenta_fidelizacion (
    usuario_id                     BIGINT       NOT NULL,
    codigo                         VARCHAR(12)  NOT NULL,
    premium_desde                  DATETIME(3)  NULL,
    premium_hasta                  DATE         NULL,
    premium_origen                 VARCHAR(10)  NULL,
    premium_automatico_bloqueado   TINYINT(1)   NOT NULL DEFAULT 0,
    ultimo_cumpleanos              INT          NULL,
    creado_en                      DATETIME(3)  NOT NULL,
    actualizado_en                 DATETIME(3)  NOT NULL,
    CONSTRAINT pk_cuenta_fidelizacion PRIMARY KEY (usuario_id),
    CONSTRAINT uq_cuenta_codigo UNIQUE (codigo),
    CONSTRAINT ck_cuenta_premium_origen CHECK (premium_origen IS NULL OR premium_origen IN ('AUTOMATICO', 'MANUAL')),
    CONSTRAINT fk_cuenta_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Recompensas
-- ---------------------------------------------------------------------
CREATE TABLE recompensa (
    id                 BIGINT         NOT NULL AUTO_INCREMENT,
    nombre             VARCHAR(80)    NOT NULL,
    descripcion        VARCHAR(300)   NULL,
    tipo               VARCHAR(10)    NOT NULL,
    puntos             INT            NOT NULL,
    variante_id        BIGINT         NULL,
    porcentaje         DECIMAL(5,2)   NULL,
    tope               DECIMAL(12,2)  NULL,
    stock              INT            NULL,
    solo_premium       TINYINT(1)     NOT NULL DEFAULT 0,
    regalo_cumpleanos  TINYINT(1)     NOT NULL DEFAULT 0,
    activa             TINYINT(1)     NOT NULL DEFAULT 1,
    orden              INT            NOT NULL DEFAULT 0,
    creado_en          DATETIME(3)    NOT NULL,
    actualizado_en     DATETIME(3)    NOT NULL,
    CONSTRAINT pk_recompensa PRIMARY KEY (id),
    CONSTRAINT uq_recompensa_nombre UNIQUE (nombre),
    CONSTRAINT ck_recompensa_tipo CHECK (tipo IN ('PRODUCTO', 'DESCUENTO', 'OBJETO')),
    CONSTRAINT ck_recompensa_puntos CHECK (puntos > 0),
    CONSTRAINT ck_recompensa_datos CHECK (
        (tipo = 'PRODUCTO' AND variante_id IS NOT NULL) OR
        (tipo = 'DESCUENTO' AND porcentaje > 0 AND porcentaje <= 100) OR
        (tipo = 'OBJETO')),
    CONSTRAINT ck_recompensa_stock CHECK (stock IS NULL OR stock >= 0),
    CONSTRAINT fk_recompensa_variante FOREIGN KEY (variante_id) REFERENCES producto_variante (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Cupones: lo que el cliente canjeó (o eligió de regalo de cumpleaños).
-- Guarda una copia de la recompensa (si después cambia, el cupón no).
-- DISPONIBLE -> USADO (en un pedido, o el objeto entregado) | ANULADO | VENCIDO
-- Mientras el pedido no se cierra, el cupón aplicado se puede quitar.
-- ---------------------------------------------------------------------
CREATE TABLE cupon (
    id                BIGINT         NOT NULL AUTO_INCREMENT,
    codigo            VARCHAR(12)    NOT NULL,
    usuario_id        BIGINT         NOT NULL,
    recompensa_id     BIGINT         NOT NULL,
    nombre            VARCHAR(80)    NOT NULL,
    tipo              VARCHAR(10)    NOT NULL,
    variante_id       BIGINT         NULL,
    porcentaje        DECIMAL(5,2)   NULL,
    tope              DECIMAL(12,2)  NULL,
    puntos            INT            NOT NULL,
    origen            VARCHAR(10)    NOT NULL,
    estado            VARCHAR(10)    NOT NULL,
    vence_en          DATE           NOT NULL,
    pedido_id         BIGINT         NULL,
    descuento         DECIMAL(12,2)  NULL,
    sucursal_id       BIGINT         NULL,
    usado_en          DATETIME(3)    NULL,
    usado_por_id      BIGINT         NULL,
    motivo_anulacion  VARCHAR(200)   NULL,
    creado_en         DATETIME(3)    NOT NULL,
    actualizado_en    DATETIME(3)    NOT NULL,
    CONSTRAINT pk_cupon PRIMARY KEY (id),
    CONSTRAINT uq_cupon_codigo UNIQUE (codigo),
    CONSTRAINT ck_cupon_tipo CHECK (tipo IN ('PRODUCTO', 'DESCUENTO', 'OBJETO')),
    CONSTRAINT ck_cupon_origen CHECK (origen IN ('PUNTOS', 'CUMPLEANOS')),
    CONSTRAINT ck_cupon_estado CHECK (estado IN ('DISPONIBLE', 'USADO', 'ANULADO', 'VENCIDO')),
    CONSTRAINT ck_cupon_puntos CHECK (puntos >= 0),
    CONSTRAINT fk_cupon_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id),
    CONSTRAINT fk_cupon_recompensa FOREIGN KEY (recompensa_id) REFERENCES recompensa (id),
    CONSTRAINT fk_cupon_pedido FOREIGN KEY (pedido_id) REFERENCES pedido (id),
    CONSTRAINT fk_cupon_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_cupon_usado_por FOREIGN KEY (usado_por_id) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_cupon_usuario ON cupon (usuario_id, estado, vence_en);
CREATE INDEX ix_cupon_pedido ON cupon (pedido_id);

-- ---------------------------------------------------------------------
-- Movimientos de puntos (solo inserción) y lotes (cada acreditación con su
-- vencimiento; los canjes consumen primero los que vencen antes).
-- ---------------------------------------------------------------------
CREATE TABLE movimiento_puntos (
    id              BIGINT        NOT NULL AUTO_INCREMENT,
    usuario_id      BIGINT        NOT NULL,
    tipo            VARCHAR(12)   NOT NULL,
    puntos          INT           NOT NULL,
    saldo_despues   INT           NOT NULL,
    pedido_id       BIGINT        NULL,
    cupon_id        BIGINT        NULL,
    motivo          VARCHAR(200)  NULL,
    registrado_por  BIGINT        NULL,
    creado_en       DATETIME(3)   NOT NULL,
    CONSTRAINT pk_movimiento_puntos PRIMARY KEY (id),
    CONSTRAINT ck_movimiento_puntos_tipo CHECK (tipo IN ('GANADOS', 'CANJE', 'VENCIDOS', 'DEVOLUCION', 'CUMPLEANOS', 'AJUSTE')),
    CONSTRAINT ck_movimiento_puntos_valor CHECK (puntos <> 0 AND saldo_despues >= 0),
    CONSTRAINT fk_movimiento_puntos_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id),
    CONSTRAINT fk_movimiento_puntos_pedido FOREIGN KEY (pedido_id) REFERENCES pedido (id),
    CONSTRAINT fk_movimiento_puntos_cupon FOREIGN KEY (cupon_id) REFERENCES cupon (id),
    CONSTRAINT fk_movimiento_puntos_registro FOREIGN KEY (registrado_por) REFERENCES usuario (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_movimiento_puntos_usuario ON movimiento_puntos (usuario_id, creado_en);

CREATE TRIGGER trg_movimiento_puntos_sin_update BEFORE UPDATE ON movimiento_puntos
FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'movimiento_puntos es de solo insercion';

CREATE TRIGGER trg_movimiento_puntos_sin_delete BEFORE DELETE ON movimiento_puntos
FOR EACH ROW SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'movimiento_puntos es de solo insercion';

CREATE TABLE lote_puntos (
    id              BIGINT       NOT NULL AUTO_INCREMENT,
    usuario_id      BIGINT       NOT NULL,
    movimiento_id   BIGINT       NOT NULL,
    puntos          INT          NOT NULL,
    restante        INT          NOT NULL,
    vence_en        DATE         NOT NULL,
    CONSTRAINT pk_lote_puntos PRIMARY KEY (id),
    CONSTRAINT ck_lote_puntos CHECK (puntos > 0 AND restante >= 0 AND restante <= puntos),
    CONSTRAINT fk_lote_puntos_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id),
    CONSTRAINT fk_lote_puntos_movimiento FOREIGN KEY (movimiento_id) REFERENCES movimiento_puntos (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

CREATE INDEX ix_lote_puntos_usuario ON lote_puntos (usuario_id, vence_en);

-- De qué lotes salieron los puntos de cada cupón (para devolverlos si se anula).
CREATE TABLE cupon_lote (
    cupon_id  BIGINT  NOT NULL,
    lote_id   BIGINT  NOT NULL,
    puntos    INT     NOT NULL,
    CONSTRAINT pk_cupon_lote PRIMARY KEY (cupon_id, lote_id),
    CONSTRAINT ck_cupon_lote CHECK (puntos > 0),
    CONSTRAINT fk_cupon_lote_cupon FOREIGN KEY (cupon_id) REFERENCES cupon (id),
    CONSTRAINT fk_cupon_lote_lote FOREIGN KEY (lote_id) REFERENCES lote_puntos (id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- ---------------------------------------------------------------------
-- Pedido: descuento por cupones y puntos ganados (vacío = todavía no se
-- acreditaron; 0 = no suma, por ejemplo sin cliente identificado).
-- total = subtotal + costo_envio - descuento
-- ---------------------------------------------------------------------
ALTER TABLE pedido ADD COLUMN descuento DECIMAL(12,2) NOT NULL DEFAULT 0 AFTER costo_envio;
ALTER TABLE pedido ADD COLUMN puntos_ganados INT NULL AFTER pagado;
ALTER TABLE pedido ADD CONSTRAINT ck_pedido_descuento CHECK (descuento >= 0);

-- ---------------------------------------------------------------------
-- Recompensas de ejemplo (se pueden cambiar en Fidelización → Recompensas)
-- ---------------------------------------------------------------------
INSERT INTO recompensa (nombre, descripcion, tipo, puntos, variante_id, solo_premium, regalo_cumpleanos, orden, creado_en, actualizado_en)
SELECT 'Medialuna de regalo', 'Una medialuna de manteca.', 'PRODUCTO', 60, v.id, 0, 0, 10, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)
FROM producto_variante v JOIN producto p ON p.id = v.producto_id WHERE p.nombre = 'Medialuna de manteca' AND v.nombre = 'Unidad';

INSERT INTO recompensa (nombre, descripcion, tipo, puntos, variante_id, solo_premium, regalo_cumpleanos, orden, creado_en, actualizado_en)
SELECT 'Café con leche pequeño', 'Un café con leche pequeño (las opciones se pagan aparte).', 'PRODUCTO', 180, v.id, 0, 0, 20, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)
FROM producto_variante v JOIN producto p ON p.id = v.producto_id WHERE p.nombre = 'Café con leche' AND v.nombre = 'Pequeño';

INSERT INTO recompensa (nombre, descripcion, tipo, puntos, variante_id, solo_premium, regalo_cumpleanos, orden, creado_en, actualizado_en)
SELECT 'Porción de carrot cake', 'Una porción de carrot cake con frosting.', 'PRODUCTO', 240, v.id, 0, 1, 30, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)
FROM producto_variante v JOIN producto p ON p.id = v.producto_id WHERE p.nombre = 'Carrot cake' AND v.nombre = 'Porción';

INSERT INTO recompensa (nombre, descripcion, tipo, puntos, variante_id, solo_premium, regalo_cumpleanos, orden, creado_en, actualizado_en)
SELECT 'Porción de cheesecake', 'Una porción de cheesecake de frutos rojos.', 'PRODUCTO', 260, v.id, 0, 1, 40, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)
FROM producto_variante v JOIN producto p ON p.id = v.producto_id WHERE p.nombre = 'Cheesecake de frutos rojos' AND v.nombre = 'Porción';

INSERT INTO recompensa (nombre, descripcion, tipo, puntos, variante_id, solo_premium, regalo_cumpleanos, orden, creado_en, actualizado_en)
SELECT 'Latte Lila mediano', 'La bebida de la casa, de regalo.', 'PRODUCTO', 300, v.id, 1, 0, 50, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)
FROM producto_variante v JOIN producto p ON p.id = v.producto_id WHERE p.nombre = 'Latte Lila' AND v.nombre = 'Mediano';

INSERT INTO recompensa (nombre, descripcion, tipo, puntos, porcentaje, tope, solo_premium, regalo_cumpleanos, orden, creado_en, actualizado_en) VALUES
('10 % de descuento', 'En todo el pedido, hasta $ 5.000 de descuento.', 'DESCUENTO', 200, 10.00, 5000.00, 0, 1, 60, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('20 % de descuento', 'En todo el pedido, hasta $ 10.000 de descuento.', 'DESCUENTO', 450, 20.00, 10000.00, 1, 0, 70, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));

INSERT INTO recompensa (nombre, descripcion, tipo, puntos, stock, solo_premium, regalo_cumpleanos, orden, creado_en, actualizado_en) VALUES
('Sticker de Bon y Bun', 'Para la compu o el termo.', 'OBJETO', 120, 300, 0, 0, 80, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Libreta Bon&Bun', 'Libreta de tapa dura con los conejos.', 'OBJETO', 900, 50, 0, 0, 90, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Peluche de Bon o Bun', 'Edición de colección (a elección, según disponibilidad).', 'OBJETO', 2500, 20, 1, 0, 100, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));

-- #####################################################################
-- V012__costo_historico_ventas
-- #####################################################################
-- =====================================================================
-- Bon&Bun Coffee — Migración V012: costo histórico de lo vendido
--
-- Al entregar un pedido (o cerrar la mesa) se guarda en cada producto
-- vendido cuánto costó hacer una unidad según su receta y el costo de los
-- insumos en ese momento. Los reportes de rentabilidad usan ese valor: si
-- después sube la leche, las ventas pasadas no cambian.
-- Las ventas anteriores a esta migración no lo tienen: los reportes las
-- estiman con el costo actual y lo indican.
-- =====================================================================
ALTER TABLE pedido_item ADD COLUMN costo_unitario DECIMAL(12,4) NULL AFTER desechos;

CREATE INDEX ix_pedido_fecha_estado ON pedido (fecha_local, estado);

-- #####################################################################
-- V013__ficha_empleado
-- #####################################################################
-- =====================================================================
-- V013: ficha del empleado (datos personales, salud y documentos).
--
-- * Los datos personales (DNI, CUIL, domicilio, contacto de emergencia)
--   los ven quienes gestionan empleados o los dan de alta.
-- * Los de salud (grupo sanguíneo, obra social, observaciones, apto médico
--   y la ficha médica adjunta) son datos sensibles (Ley 25.326): solo con
--   el permiso nuevo "personal.datos_sensibles" (admin y superadmin).
-- * Los archivos se guardan en la base (como las fotos de productos), se
--   identifican por su contenido (PDF, PNG, JPG o WebP) y cada descarga
--   queda en la auditoría.
-- =====================================================================

CREATE TABLE empleado_ficha (
    empleado_id            BIGINT        NOT NULL,
    dni                    VARCHAR(8)    NULL,
    cuil                   CHAR(11)      NULL,
    fecha_nacimiento       DATE          NULL,
    nacionalidad           VARCHAR(60)   NULL,
    domicilio              VARCHAR(160)  NULL,
    localidad              VARCHAR(80)   NULL,
    emergencia_nombre      VARCHAR(100)  NULL,
    emergencia_vinculo     VARCHAR(40)   NULL,
    emergencia_telefono    VARCHAR(30)   NULL,
    grupo_sanguineo        VARCHAR(3)    NULL,
    obra_social            VARCHAR(80)   NULL,
    obra_social_numero     VARCHAR(40)   NULL,
    salud_observaciones    VARCHAR(500)  NULL,
    apto_medico_vence      DATE          NULL,
    actualizado_en         DATETIME(3)   NOT NULL,
    actualizado_por_id     BIGINT        NULL,
    CONSTRAINT pk_empleado_ficha PRIMARY KEY (empleado_id),
    CONSTRAINT fk_empleado_ficha_empleado FOREIGN KEY (empleado_id) REFERENCES empleado (id),
    CONSTRAINT fk_empleado_ficha_usuario FOREIGN KEY (actualizado_por_id) REFERENCES usuario (id),
    CONSTRAINT uq_empleado_ficha_dni UNIQUE (dni),
    CONSTRAINT uq_empleado_ficha_cuil UNIQUE (cuil),
    CONSTRAINT ck_empleado_ficha_grupo CHECK (grupo_sanguineo IS NULL OR grupo_sanguineo IN ('0+', '0-', 'A+', 'A-', 'B+', 'B-', 'AB+', 'AB-'))
) ENGINE = InnoDB;

CREATE TABLE empleado_documento (
    id                BIGINT        NOT NULL AUTO_INCREMENT,
    empleado_id       BIGINT        NOT NULL,
    tipo              VARCHAR(20)   NOT NULL,
    nombre_archivo    VARCHAR(160)  NOT NULL,
    tipo_mime         VARCHAR(40)   NOT NULL,
    tamano_bytes      INT           NOT NULL,
    sha256            CHAR(64)      NOT NULL,
    contenido         MEDIUMBLOB    NOT NULL,
    descripcion       VARCHAR(160)  NULL,
    subido_en         DATETIME(3)   NOT NULL,
    subido_por_id     BIGINT        NULL,
    CONSTRAINT pk_empleado_documento PRIMARY KEY (id),
    CONSTRAINT fk_empleado_documento_empleado FOREIGN KEY (empleado_id) REFERENCES empleado (id),
    CONSTRAINT fk_empleado_documento_usuario FOREIGN KEY (subido_por_id) REFERENCES usuario (id),
    CONSTRAINT ck_empleado_documento_tipo CHECK (tipo IN ('DNI', 'FICHA_MEDICA', 'CURRICULUM', 'OTRO')),
    INDEX ix_empleado_documento_empleado (empleado_id, tipo)
) ENGINE = InnoDB;

INSERT INTO permiso (codigo, modulo, nombre, descripcion, orden) VALUES
('personal.datos_sensibles', 'empleados', 'Ver datos de salud del personal',
 'Grupo sanguíneo, obra social, apto médico y ficha médica de los empleados. Cada consulta queda registrada.', 1605);

INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo IN ('ADMIN', 'SUPERADMIN') AND p.codigo = 'personal.datos_sensibles';

-- #####################################################################
-- V014__promociones
-- #####################################################################
-- =====================================================================
-- V014: promociones (etapa 9).
--
-- Una promoción da un beneficio sobre los productos del pedido:
--   PORCENTAJE      x % de descuento (con tope opcional)
--   MONTO           $ x menos (nunca más que lo que suman los productos)
--   PRECIO_FIJO     el combo armado con sus grupos cuesta $ x (las opciones extra se cobran aparte)
--   SEGUNDA_UNIDAD  x % en la unidad más barata de cada par (100 = 2x1)
--   REGALO          una unidad sin cargo (la más cara de las elegibles, sin opciones; tope opcional)
-- Grupos: "bebida + acompañamiento" son dos grupos de 1 unidad. Cada grupo
-- acepta productos o categorías; sin grupos, vale para todo el pedido.
-- Aplicación: AUTOMATICA (la calcula el sistema), CODIGO (el cliente o la
-- caja ingresan el código) o MANUAL (la aplica el personal con motivo).
-- Por defecto no se combinan; el servidor recalcula todo en cada cambio.
-- =====================================================================

CREATE TABLE promocion (
    id                     BIGINT         NOT NULL AUTO_INCREMENT,
    nombre                 VARCHAR(80)    NOT NULL,
    descripcion            VARCHAR(300)   NULL,
    beneficio              VARCHAR(16)    NOT NULL,
    valor                  DECIMAL(12,2)  NOT NULL,
    tope                   DECIMAL(12,2)  NULL,
    aplicacion             VARCHAR(12)    NOT NULL,
    codigo                 VARCHAR(30)    NULL,
    segmento               VARCHAR(12)    NOT NULL DEFAULT 'TODOS',
    canales                VARCHAR(8)     NOT NULL DEFAULT 'TODOS',
    monto_minimo           DECIMAL(12,2)  NULL,
    vigente_desde          DATE           NULL,
    vigente_hasta          DATE           NULL,
    dias_semana            INT            NOT NULL DEFAULT 127,
    hora_desde             TIME           NULL,
    hora_hasta             TIME           NULL,
    limite_usos            INT            NULL,
    limite_por_cliente     INT            NULL,
    limite_cliente_anual   TINYINT(1)     NOT NULL DEFAULT 0,
    prioridad              INT            NOT NULL DEFAULT 0,
    combinable             TINYINT(1)     NOT NULL DEFAULT 0,
    combina_con_cupones    TINYINT(1)     NOT NULL DEFAULT 0,
    activa                 TINYINT(1)     NOT NULL DEFAULT 0,
    creado_en              DATETIME(3)    NOT NULL,
    actualizado_en         DATETIME(3)    NOT NULL,
    actualizado_por_id     BIGINT         NULL,
    CONSTRAINT pk_promocion PRIMARY KEY (id),
    CONSTRAINT uq_promocion_nombre UNIQUE (nombre),
    CONSTRAINT uq_promocion_codigo UNIQUE (codigo),
    CONSTRAINT fk_promocion_usuario FOREIGN KEY (actualizado_por_id) REFERENCES usuario (id),
    CONSTRAINT ck_promocion_beneficio CHECK (beneficio IN ('PORCENTAJE', 'MONTO', 'PRECIO_FIJO', 'SEGUNDA_UNIDAD', 'REGALO')),
    CONSTRAINT ck_promocion_aplicacion CHECK (aplicacion IN ('AUTOMATICA', 'CODIGO', 'MANUAL')),
    CONSTRAINT ck_promocion_segmento CHECK (segmento IN ('TODOS', 'CLIENTES', 'NUEVOS', 'PREMIUM', 'CUMPLEANOS')),
    CONSTRAINT ck_promocion_canales CHECK (canales IN ('TODOS', 'LOCAL', 'APP')),
    CONSTRAINT ck_promocion_valor CHECK (valor >= 0),
    CONSTRAINT ck_promocion_dias CHECK (dias_semana BETWEEN 1 AND 127)
) ENGINE = InnoDB;

-- Sucursales donde vale (sin filas: en todas).
CREATE TABLE promocion_sucursal (
    promocion_id   BIGINT  NOT NULL,
    sucursal_id    BIGINT  NOT NULL,
    CONSTRAINT pk_promocion_sucursal PRIMARY KEY (promocion_id, sucursal_id),
    CONSTRAINT fk_promocion_sucursal_promocion FOREIGN KEY (promocion_id) REFERENCES promocion (id) ON DELETE CASCADE,
    CONSTRAINT fk_promocion_sucursal_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id)
) ENGINE = InnoDB;

CREATE TABLE promocion_grupo (
    id             BIGINT       NOT NULL AUTO_INCREMENT,
    promocion_id   BIGINT       NOT NULL,
    nombre         VARCHAR(60)  NOT NULL,
    cantidad       INT          NOT NULL DEFAULT 1,
    orden          INT          NOT NULL DEFAULT 0,
    CONSTRAINT pk_promocion_grupo PRIMARY KEY (id),
    CONSTRAINT fk_promocion_grupo_promocion FOREIGN KEY (promocion_id) REFERENCES promocion (id) ON DELETE CASCADE,
    CONSTRAINT ck_promocion_grupo_cantidad CHECK (cantidad BETWEEN 1 AND 20)
) ENGINE = InnoDB;

-- Qué entra en cada grupo (sin filas: cualquier producto).
CREATE TABLE promocion_grupo_item (
    grupo_id       BIGINT       NOT NULL,
    tipo           VARCHAR(10)  NOT NULL,
    referencia_id  BIGINT       NOT NULL,
    CONSTRAINT pk_promocion_grupo_item PRIMARY KEY (grupo_id, tipo, referencia_id),
    CONSTRAINT fk_promocion_grupo_item_grupo FOREIGN KEY (grupo_id) REFERENCES promocion_grupo (id) ON DELETE CASCADE,
    CONSTRAINT ck_promocion_grupo_item_tipo CHECK (tipo IN ('PRODUCTO', 'CATEGORIA'))
) ENGINE = InnoDB;

-- Cada promoción aplicada a un pedido (con el nombre copiado, por si después cambia).
CREATE TABLE pedido_promocion (
    id                BIGINT         NOT NULL AUTO_INCREMENT,
    pedido_id         BIGINT         NOT NULL,
    promocion_id      BIGINT         NOT NULL,
    nombre            VARCHAR(80)    NOT NULL,
    origen            VARCHAR(12)    NOT NULL,
    descuento         DECIMAL(12,2)  NOT NULL DEFAULT 0,
    detalle           VARCHAR(200)   NULL,
    motivo            VARCHAR(200)   NULL,
    cliente_usuario_id BIGINT        NULL,
    aplicada_por_id   BIGINT         NULL,
    creado_en         DATETIME(3)    NOT NULL,
    actualizado_en    DATETIME(3)    NOT NULL,
    CONSTRAINT pk_pedido_promocion PRIMARY KEY (id),
    CONSTRAINT uq_pedido_promocion UNIQUE (pedido_id, promocion_id),
    CONSTRAINT fk_pedido_promocion_pedido FOREIGN KEY (pedido_id) REFERENCES pedido (id),
    CONSTRAINT fk_pedido_promocion_promocion FOREIGN KEY (promocion_id) REFERENCES promocion (id),
    CONSTRAINT fk_pedido_promocion_cliente FOREIGN KEY (cliente_usuario_id) REFERENCES usuario (id),
    CONSTRAINT fk_pedido_promocion_usuario FOREIGN KEY (aplicada_por_id) REFERENCES usuario (id),
    CONSTRAINT ck_pedido_promocion_origen CHECK (origen IN ('AUTOMATICA', 'CODIGO', 'MANUAL')),
    INDEX ix_pedido_promocion_promocion (promocion_id, cliente_usuario_id)
) ENGINE = InnoDB;

-- pedido.descuento sigue siendo el total (cupones + promociones); esta es la parte de promociones.
ALTER TABLE pedido ADD COLUMN descuento_promociones DECIMAL(12,2) NOT NULL DEFAULT 0 AFTER descuento;

INSERT INTO permiso (codigo, modulo, nombre, descripcion, orden) VALUES
('promociones.aplicar', 'promociones', 'Aplicar promociones en un pedido',
 'Cargar un código o aplicar una promoción manual (por ejemplo, con acreditación de estudiante), con motivo.', 1505);

INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo IN ('CAJERO', 'ENCARGADO', 'GERENTE', 'ADMIN', 'SUPERADMIN') AND p.codigo = 'promociones.aplicar';

-- ---------------------------------------------------------------------
-- Catálogo inicial (todas en pausa: revisá valores y márgenes antes de activarlas).
-- dias_semana: lunes = 1, martes = 2, miércoles = 4, jueves = 8, viernes = 16, sábado = 32, domingo = 64.
-- ---------------------------------------------------------------------
INSERT INTO promocion (nombre, descripcion, beneficio, valor, tope, aplicacion, codigo, segmento, canales, monto_minimo,
    dias_semana, hora_desde, hora_hasta, limite_por_cliente, limite_cliente_anual, prioridad, combinable, combina_con_cupones, activa, creado_en, actualizado_en) VALUES
('Desayuno Bon', 'Café o infusión + medialunas o tostadas: 10% en el combo.', 'PORCENTAJE', 10, NULL, 'AUTOMATICA', NULL, 'TODOS', 'TODOS', NULL,
    127, '07:00:00', '12:00:00', NULL, 0, 10, 0, 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Merienda Bun', 'Bebida fría o caliente + porción de torta o brownie: 15% en el combo.', 'PORCENTAJE', 15, NULL, 'AUTOMATICA', NULL, 'TODOS', 'TODOS', NULL,
    127, '16:00:00', '20:00:00', NULL, 0, 10, 0, 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Dúo Bon&Bun', 'Dos bebidas + dos acompañamientos a precio especial (las opciones extra se cobran aparte).', 'PRECIO_FIJO', 14000, NULL, 'AUTOMATICA', NULL, 'TODOS', 'TODOS', NULL,
    127, NULL, NULL, NULL, 0, 20, 0, 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Hora Dulce', '20% en pastelería de 16 a 18.', 'PORCENTAJE', 20, NULL, 'AUTOMATICA', NULL, 'TODOS', 'TODOS', NULL,
    127, '16:00:00', '18:00:00', NULL, 0, 5, 0, 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Student Day', '10% para estudiantes de lunes a viernes. La caja la aplica al ver la libreta o credencial vigente.', 'PORCENTAJE', 10, 5000, 'MANUAL', NULL, 'TODOS', 'LOCAL', NULL,
    31, NULL, NULL, NULL, 0, 0, 0, 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Bienvenida Bon&Bun', '10% en la primera compra con el código BIENVENIDA10.', 'PORCENTAJE', 10, 5000, 'CODIGO', 'BIENVENIDA10', 'NUEVOS', 'TODOS', NULL,
    127, NULL, NULL, 1, 0, 0, 0, 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Cumpleaños Bon&Bun', 'Una bebida o un postre de regalo cerca del cumpleaños (una vez por año). La caja verifica el DNI.', 'REGALO', 0, 6000, 'MANUAL', NULL, 'CUMPLEANOS', 'TODOS', NULL,
    127, NULL, NULL, 1, 1, 0, 0, 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Cliente VIP', '15% para clientes premium.', 'PORCENTAJE', 15, 8000, 'AUTOMATICA', NULL, 'PREMIUM', 'TODOS', NULL,
    127, NULL, NULL, NULL, 0, 0, 0, 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('Trae a un amigo', '10% para quien viene invitado por un cliente (anotá en el motivo quién lo invitó).', 'PORCENTAJE', 10, 5000, 'MANUAL', NULL, 'CLIENTES', 'TODOS', NULL,
    127, NULL, NULL, 1, 0, 0, 0, 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));

-- Grupos de los combos y de las promociones por categoría.
INSERT INTO promocion_grupo (promocion_id, nombre, cantidad, orden)
SELECT p.id, g.nombre, g.cantidad, g.orden FROM promocion p JOIN (
    SELECT 'Desayuno Bon' AS promo, 'Bebida caliente' AS nombre, 1 AS cantidad, 1 AS orden UNION ALL
    SELECT 'Desayuno Bon', 'Medialunas o tostadas', 1, 2 UNION ALL
    SELECT 'Merienda Bun', 'Bebida', 1, 1 UNION ALL
    SELECT 'Merienda Bun', 'Pastelería', 1, 2 UNION ALL
    SELECT 'Dúo Bon&Bun', 'Bebidas', 2, 1 UNION ALL
    SELECT 'Dúo Bon&Bun', 'Acompañamientos', 2, 2 UNION ALL
    SELECT 'Hora Dulce', 'Pastelería', 1, 1 UNION ALL
    SELECT 'Cumpleaños Bon&Bun', 'Bebida o postre', 1, 1
) g ON g.promo = p.nombre;

INSERT INTO promocion_grupo_item (grupo_id, tipo, referencia_id)
SELECT g.id, 'CATEGORIA', c.id
FROM promocion_grupo g
JOIN promocion p ON p.id = g.promocion_id
JOIN categoria c ON (
       (g.nombre IN ('Bebida caliente') AND c.nombre IN ('Cafés', 'Especiales Bon&Bun', 'Sin café'))
    OR (g.nombre IN ('Bebida', 'Bebidas') AND c.nombre IN ('Cafés', 'Especiales Bon&Bun', 'Sin café', 'Frías'))
    OR (g.nombre = 'Medialunas o tostadas' AND c.nombre IN ('Pastelería', 'Salado'))
    OR (g.nombre = 'Pastelería' AND c.nombre = 'Pastelería')
    OR (g.nombre = 'Acompañamientos' AND c.nombre IN ('Pastelería', 'Salado'))
    OR (g.nombre = 'Bebida o postre' AND c.nombre IN ('Cafés', 'Especiales Bon&Bun', 'Sin café', 'Frías', 'Pastelería')));

-- #####################################################################
-- V015__invitar_amigos
-- #####################################################################
-- =====================================================================
-- V015: "Trae a un amigo" automático.
--
-- Cada cliente tiene su código para invitar (AMIGO + 5 letras/números).
-- Quien se registra con ese código (o lo carga antes de su primera compra)
-- queda como invitado: su primera compra tiene la promoción para invitados.
-- Cuando esa primera compra se entrega, quien lo invitó gana un beneficio
-- para su próxima compra (una vez por cada amigo; con tope anual).
-- =====================================================================

ALTER TABLE cuenta_fidelizacion ADD COLUMN codigo_invitacion VARCHAR(12) NULL AFTER codigo;
ALTER TABLE cuenta_fidelizacion ADD CONSTRAINT uq_cuenta_codigo_invitacion UNIQUE (codigo_invitacion);

CREATE TABLE invitacion (
    invitado_usuario_id    BIGINT       NOT NULL,
    invitador_usuario_id   BIGINT       NOT NULL,
    codigo                 VARCHAR(12)  NOT NULL,
    creado_en              DATETIME(3)  NOT NULL,
    CONSTRAINT pk_invitacion PRIMARY KEY (invitado_usuario_id),
    CONSTRAINT fk_invitacion_invitado FOREIGN KEY (invitado_usuario_id) REFERENCES usuario (id),
    CONSTRAINT fk_invitacion_invitador FOREIGN KEY (invitador_usuario_id) REFERENCES usuario (id),
    CONSTRAINT ck_invitacion_distintos CHECK (invitado_usuario_id <> invitador_usuario_id),
    INDEX ix_invitacion_invitador (invitador_usuario_id)
) ENGINE = InnoDB;

ALTER TABLE promocion DROP CHECK ck_promocion_segmento;
ALTER TABLE promocion ADD CONSTRAINT ck_promocion_segmento
    CHECK (segmento IN ('TODOS', 'CLIENTES', 'NUEVOS', 'PREMIUM', 'CUMPLEANOS', 'INVITADOS', 'INVITADORES'));

-- La promoción manual de la V014 pasa a ser automática para el invitado (sigue en pausa).
UPDATE promocion
SET nombre = 'Trae a un amigo: invitado',
    descripcion = '10% en la primera compra de quien se registró con el código de un cliente.',
    aplicacion = 'AUTOMATICA', segmento = 'INVITADOS', limite_por_cliente = 1, limite_cliente_anual = 0,
    actualizado_en = UTC_TIMESTAMP(3)
WHERE nombre = 'Trae a un amigo';

INSERT INTO promocion (nombre, descripcion, beneficio, valor, tope, aplicacion, codigo, segmento, canales, monto_minimo,
    dias_semana, hora_desde, hora_hasta, limite_por_cliente, limite_cliente_anual, prioridad, combinable, combina_con_cupones, activa, creado_en, actualizado_en)
VALUES ('Trae a un amigo: quien invita', '10% en la próxima compra por cada amigo invitado que ya hizo su primera compra (hasta 10 por año).',
    'PORCENTAJE', 10, 5000, 'AUTOMATICA', NULL, 'INVITADORES', 'TODOS', NULL,
    127, NULL, NULL, 10, 1, 0, 0, 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));

-- #####################################################################
-- V016__personal_y_turnos
-- #####################################################################
-- =====================================================================
-- V016: gestión de personal — puestos, datos laborales, disponibilidad,
-- planificación semanal de turnos, asistencia (entrada, salida y
-- descansos), incidencias, solicitudes con aprobación e historial.
--
-- Criterios:
--  * La planificación (turno_trabajo) y la asistencia real (asistencia)
--    se guardan separadas, para poder compararlas.
--  * Los horarios de los turnos son la hora local de la sucursal
--    (inicio y fin como DATETIME, así un turno puede pasar la medianoche).
--    Las marcas reales de asistencia se guardan en UTC, como el resto de
--    las fechas del sistema.
--  * Nada se borra: los turnos se cancelan, las correcciones se aprueban
--    y todo cambio queda en historial_personal (valor anterior, nuevo,
--    motivo, quién y cuándo) además de la auditoría general.
--  * Las reglas laborales (descanso mínimo, horas máximas, tolerancia)
--    son configurables y solo generan advertencias: el sistema registra y
--    controla, no reemplaza el asesoramiento laboral ni el convenio.
-- =====================================================================


-- Puestos de trabajo (no confundir con los roles de acceso al sistema).
CREATE TABLE puesto (
    id              BIGINT        NOT NULL AUTO_INCREMENT,
    codigo          VARCHAR(30)   NOT NULL,
    nombre          VARCHAR(60)   NOT NULL,
    descripcion     VARCHAR(255)  NULL,
    color           CHAR(7)       NOT NULL DEFAULT '#B5838D',
    critico         TINYINT(1)    NOT NULL DEFAULT 0,
    activo          TINYINT(1)    NOT NULL DEFAULT 1,
    creado_en       DATETIME(3)   NOT NULL,
    actualizado_en  DATETIME(3)   NOT NULL,
    CONSTRAINT pk_puesto PRIMARY KEY (id),
    CONSTRAINT uq_puesto_codigo UNIQUE (codigo),
    CONSTRAINT uq_puesto_nombre UNIQUE (nombre)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

INSERT INTO puesto (codigo, nombre, descripcion, color, critico, creado_en, actualizado_en) VALUES
('BARISTA',   'Barista',    'Preparación de bebidas en barra.',             '#8E6C88', 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('CAJA',      'Caja',       'Cobros y atención en mostrador.',              '#6D9DC5', 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('SALON',     'Salón',      'Atención de mesas (mozos y mozas).',           '#E5989B', 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('COCINA',    'Cocina',     'Cocina y pastelería.',                         '#B08968', 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)),
('ENCARGADO', 'Encargado/a','Supervisión de la sucursal durante el turno.', '#6B705C', 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));

-- Datos laborales del empleado. El costo por hora es información
-- confidencial: solo con el permiso "personal.costos".
ALTER TABLE empleado
    ADD COLUMN puesto_id          BIGINT        NULL AFTER estado_laboral,
    ADD COLUMN horas_semanales    DECIMAL(5,2)  NULL AFTER puesto_id,
    ADD COLUMN costo_hora         DECIMAL(12,2) NULL AFTER horas_semanales,
    ADD COLUMN notas_laborales    VARCHAR(500)  NULL AFTER costo_hora,
    ADD CONSTRAINT fk_empleado_puesto FOREIGN KEY (puesto_id) REFERENCES puesto (id),
    ADD CONSTRAINT ck_empleado_horas CHECK (horas_semanales IS NULL OR (horas_semanales > 0 AND horas_semanales <= 72)),
    ADD CONSTRAINT ck_empleado_costo CHECK (costo_hora IS NULL OR costo_hora >= 0);

-- Puesto inicial según el rol de cada empleado existente (se puede cambiar).
UPDATE empleado e
JOIN (
    SELECT ur.usuario_id, MIN(CASE r.codigo
        WHEN 'ENCARGADO' THEN 1 WHEN 'BARISTA' THEN 2 WHEN 'CAJERO' THEN 3 WHEN 'MOZO' THEN 4 WHEN 'COCINERO' THEN 5 ELSE 9 END) AS prioridad
    FROM usuario_rol ur JOIN rol r ON r.id = ur.rol_id GROUP BY ur.usuario_id
) x ON x.usuario_id = e.usuario_id
SET e.puesto_id = (SELECT p.id FROM puesto p WHERE p.codigo = CASE x.prioridad
        WHEN 1 THEN 'ENCARGADO' WHEN 2 THEN 'BARISTA' WHEN 3 THEN 'CAJA' WHEN 4 THEN 'SALON' WHEN 5 THEN 'COCINA' ELSE NULL END)
WHERE x.prioridad < 9;

-- Días y franjas en que el empleado puede trabajar (1 = lunes ... 7 = domingo).
-- Si un empleado no cargó ninguna franja, se lo considera disponible siempre.
CREATE TABLE empleado_disponibilidad (
    id              BIGINT       NOT NULL AUTO_INCREMENT,
    empleado_id     BIGINT       NOT NULL,
    dia_semana      TINYINT      NOT NULL,
    desde           TIME         NOT NULL,
    hasta           TIME         NOT NULL,
    actualizado_en  DATETIME(3)  NOT NULL,
    CONSTRAINT pk_empleado_disponibilidad PRIMARY KEY (id),
    CONSTRAINT fk_disponibilidad_empleado FOREIGN KEY (empleado_id) REFERENCES empleado (id),
    CONSTRAINT ck_disponibilidad_dia CHECK (dia_semana BETWEEN 1 AND 7),
    CONSTRAINT ck_disponibilidad_franja CHECK (hasta > desde),
    INDEX ix_disponibilidad_empleado (empleado_id, dia_semana)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Cobertura mínima de puestos por sucursal y franja (dia_semana NULL = todos los días).
CREATE TABLE cobertura_puesto (
    id              BIGINT       NOT NULL AUTO_INCREMENT,
    sucursal_id     BIGINT       NOT NULL,
    puesto_id       BIGINT       NOT NULL,
    dia_semana      TINYINT      NULL,
    desde           TIME         NOT NULL,
    hasta           TIME         NOT NULL,
    minimo          TINYINT      NOT NULL DEFAULT 1,
    CONSTRAINT pk_cobertura_puesto PRIMARY KEY (id),
    CONSTRAINT fk_cobertura_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_cobertura_puesto FOREIGN KEY (puesto_id) REFERENCES puesto (id),
    CONSTRAINT ck_cobertura_dia CHECK (dia_semana IS NULL OR dia_semana BETWEEN 1 AND 7),
    CONSTRAINT ck_cobertura_franja CHECK (hasta > desde),
    CONSTRAINT ck_cobertura_minimo CHECK (minimo BETWEEN 1 AND 20),
    INDEX ix_cobertura_sucursal (sucursal_id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Cobertura de ejemplo para la sucursal inicial: barra y caja todo el horario.
INSERT INTO cobertura_puesto (sucursal_id, puesto_id, dia_semana, desde, hasta, minimo)
SELECT s.id, p.id, NULL, '08:00:00', '20:00:00', 1
FROM sucursal s JOIN puesto p ON p.codigo IN ('BARISTA', 'CAJA')
WHERE s.id = (SELECT MIN(id) FROM sucursal);

-- Turnos planificados. Estados:
--   BORRADOR   armado (o copiado de otra semana), todavía no lo ve el empleado
--   PROGRAMADO publicado: el empleado lo ve
--   CONFIRMADO revisado y confirmado por el encargado
--   PENDIENTE  tiene una solicitud de cambio sin resolver (estado_anterior guarda a dónde vuelve)
--   CANCELADO  anulado, se conserva
--   COMPLETADO terminado (el empleado registró la salida o el encargado lo cerró)
CREATE TABLE turno_trabajo (
    id                  BIGINT        NOT NULL AUTO_INCREMENT,
    empleado_id         BIGINT        NOT NULL,
    sucursal_id         BIGINT        NOT NULL,
    puesto_id           BIGINT        NOT NULL,
    fecha               DATE          NOT NULL,
    inicio              DATETIME      NOT NULL,
    fin                 DATETIME      NOT NULL,
    descanso_minutos    SMALLINT      NOT NULL DEFAULT 0,
    estado              VARCHAR(12)   NOT NULL,
    estado_anterior     VARCHAR(12)   NULL,
    observaciones       VARCHAR(255)  NULL,
    extraordinario      TINYINT(1)    NOT NULL DEFAULT 0,
    creado_en           DATETIME(3)   NOT NULL,
    creado_por_id       BIGINT        NULL,
    actualizado_en      DATETIME(3)   NOT NULL,
    actualizado_por_id  BIGINT        NULL,
    CONSTRAINT pk_turno_trabajo PRIMARY KEY (id),
    CONSTRAINT fk_turno_trabajo_empleado FOREIGN KEY (empleado_id) REFERENCES empleado (id),
    CONSTRAINT fk_turno_trabajo_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_turno_trabajo_puesto FOREIGN KEY (puesto_id) REFERENCES puesto (id),
    CONSTRAINT fk_turno_trabajo_creado FOREIGN KEY (creado_por_id) REFERENCES usuario (id),
    CONSTRAINT fk_turno_trabajo_actualizado FOREIGN KEY (actualizado_por_id) REFERENCES usuario (id),
    CONSTRAINT ck_turno_trabajo_estado CHECK (estado IN ('BORRADOR', 'PROGRAMADO', 'CONFIRMADO', 'PENDIENTE', 'CANCELADO', 'COMPLETADO')),
    CONSTRAINT ck_turno_trabajo_horario CHECK (fin > inicio),
    CONSTRAINT ck_turno_trabajo_descanso CHECK (descanso_minutos BETWEEN 0 AND 240),
    INDEX ix_turno_trabajo_sucursal_fecha (sucursal_id, fecha),
    INDEX ix_turno_trabajo_empleado_inicio (empleado_id, inicio)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Asistencia real: una por turno (o sin turno, si fue un ingreso no planificado).
CREATE TABLE asistencia (
    id                   BIGINT        NOT NULL AUTO_INCREMENT,
    turno_id             BIGINT        NULL,
    empleado_id          BIGINT        NOT NULL,
    sucursal_id          BIGINT        NOT NULL,
    entrada              DATETIME(3)   NOT NULL,
    salida               DATETIME(3)   NULL,
    origen               VARCHAR(12)   NOT NULL DEFAULT 'EMPLEADO',
    observaciones        VARCHAR(255)  NULL,
    extra_minutos        SMALLINT      NOT NULL DEFAULT 0,
    extra_estado         VARCHAR(10)   NULL,
    revisada_por_id      BIGINT        NULL,
    revisada_en          DATETIME(3)   NULL,
    creada_en            DATETIME(3)   NOT NULL,
    CONSTRAINT pk_asistencia PRIMARY KEY (id),
    CONSTRAINT uq_asistencia_turno UNIQUE (turno_id),
    CONSTRAINT fk_asistencia_turno FOREIGN KEY (turno_id) REFERENCES turno_trabajo (id),
    CONSTRAINT fk_asistencia_empleado FOREIGN KEY (empleado_id) REFERENCES empleado (id),
    CONSTRAINT fk_asistencia_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_asistencia_revisada FOREIGN KEY (revisada_por_id) REFERENCES usuario (id),
    CONSTRAINT ck_asistencia_origen CHECK (origen IN ('EMPLEADO', 'ENCARGADO')),
    CONSTRAINT ck_asistencia_salida CHECK (salida IS NULL OR salida > entrada),
    CONSTRAINT ck_asistencia_extra CHECK (extra_estado IS NULL OR extra_estado IN ('PENDIENTE', 'APROBADA', 'RECHAZADA')),
    INDEX ix_asistencia_empleado_entrada (empleado_id, entrada),
    INDEX ix_asistencia_sucursal_entrada (sucursal_id, entrada)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Descansos tomados durante la asistencia.
CREATE TABLE asistencia_descanso (
    id             BIGINT       NOT NULL AUTO_INCREMENT,
    asistencia_id  BIGINT       NOT NULL,
    inicio         DATETIME(3)  NOT NULL,
    fin            DATETIME(3)  NULL,
    CONSTRAINT pk_asistencia_descanso PRIMARY KEY (id),
    CONSTRAINT fk_descanso_asistencia FOREIGN KEY (asistencia_id) REFERENCES asistencia (id),
    CONSTRAINT ck_descanso_fin CHECK (fin IS NULL OR fin > inicio),
    INDEX ix_descanso_asistencia (asistencia_id)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Ausencias, tardanzas, salidas anticipadas y observaciones autorizadas.
CREATE TABLE incidencia_laboral (
    id                BIGINT        NOT NULL AUTO_INCREMENT,
    empleado_id       BIGINT        NOT NULL,
    sucursal_id       BIGINT        NOT NULL,
    turno_id          BIGINT        NULL,
    fecha             DATE          NOT NULL,
    tipo              VARCHAR(25)   NOT NULL,
    minutos           SMALLINT      NULL,
    detalle           VARCHAR(255)  NULL,
    registrada_por_id BIGINT        NULL,
    registrada_en     DATETIME(3)   NOT NULL,
    CONSTRAINT pk_incidencia_laboral PRIMARY KEY (id),
    CONSTRAINT fk_incidencia_empleado FOREIGN KEY (empleado_id) REFERENCES empleado (id),
    CONSTRAINT fk_incidencia_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_incidencia_turno FOREIGN KEY (turno_id) REFERENCES turno_trabajo (id),
    CONSTRAINT fk_incidencia_usuario FOREIGN KEY (registrada_por_id) REFERENCES usuario (id),
    CONSTRAINT ck_incidencia_tipo CHECK (tipo IN ('AUSENCIA_JUSTIFICADA', 'AUSENCIA_INJUSTIFICADA', 'TARDANZA', 'SALIDA_ANTICIPADA', 'OBSERVACION')),
    INDEX ix_incidencia_empleado_fecha (empleado_id, fecha),
    INDEX ix_incidencia_sucursal_fecha (sucursal_id, fecha)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Solicitudes del personal (con flujo de aprobación).
--   CAMBIO_HORARIO         otro horario para un turno
--   DIA_LIBRE              no trabajar un día (si tiene turno, se cancela al aprobar)
--   REEMPLAZO              que otra persona cubra el turno
--   CORRECCION_ASISTENCIA  corregir una entrada o salida ya registrada
CREATE TABLE solicitud_personal (
    id                    BIGINT        NOT NULL AUTO_INCREMENT,
    empleado_id           BIGINT        NOT NULL,
    sucursal_id           BIGINT        NOT NULL,
    tipo                  VARCHAR(25)   NOT NULL,
    turno_id              BIGINT        NULL,
    asistencia_id         BIGINT        NULL,
    fecha                 DATE          NULL,
    nuevo_inicio          DATETIME(3)   NULL,
    nuevo_fin             DATETIME(3)   NULL,
    reemplazo_empleado_id BIGINT        NULL,
    motivo                VARCHAR(255)  NOT NULL,
    estado                VARCHAR(10)   NOT NULL DEFAULT 'PENDIENTE',
    respuesta             VARCHAR(255)  NULL,
    creada_en             DATETIME(3)   NOT NULL,
    resuelta_por_id       BIGINT        NULL,
    resuelta_en           DATETIME(3)   NULL,
    CONSTRAINT pk_solicitud_personal PRIMARY KEY (id),
    CONSTRAINT fk_solicitud_empleado FOREIGN KEY (empleado_id) REFERENCES empleado (id),
    CONSTRAINT fk_solicitud_sucursal FOREIGN KEY (sucursal_id) REFERENCES sucursal (id),
    CONSTRAINT fk_solicitud_turno FOREIGN KEY (turno_id) REFERENCES turno_trabajo (id),
    CONSTRAINT fk_solicitud_asistencia FOREIGN KEY (asistencia_id) REFERENCES asistencia (id),
    CONSTRAINT fk_solicitud_reemplazo FOREIGN KEY (reemplazo_empleado_id) REFERENCES empleado (id),
    CONSTRAINT fk_solicitud_resuelta FOREIGN KEY (resuelta_por_id) REFERENCES usuario (id),
    CONSTRAINT ck_solicitud_tipo CHECK (tipo IN ('CAMBIO_HORARIO', 'DIA_LIBRE', 'REEMPLAZO', 'CORRECCION_ASISTENCIA')),
    CONSTRAINT ck_solicitud_estado CHECK (estado IN ('PENDIENTE', 'APROBADA', 'RECHAZADA', 'CANCELADA')),
    INDEX ix_solicitud_sucursal_estado (sucursal_id, estado),
    INDEX ix_solicitud_empleado (empleado_id, creada_en)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Historial de cambios de turnos y asistencias: valor anterior, nuevo,
-- motivo y quién lo hizo o autorizó. Solo inserción.
CREATE TABLE historial_personal (
    id             BIGINT        NOT NULL AUTO_INCREMENT,
    entidad        VARCHAR(12)   NOT NULL,
    entidad_id     BIGINT        NOT NULL,
    empleado_id    BIGINT        NOT NULL,
    accion         VARCHAR(30)   NOT NULL,
    antes          JSON          NULL,
    despues        JSON          NULL,
    motivo         VARCHAR(255)  NULL,
    usuario_id     BIGINT        NULL,
    ocurrido_en    DATETIME(3)   NOT NULL,
    CONSTRAINT pk_historial_personal PRIMARY KEY (id),
    CONSTRAINT fk_historial_personal_empleado FOREIGN KEY (empleado_id) REFERENCES empleado (id),
    CONSTRAINT fk_historial_personal_usuario FOREIGN KEY (usuario_id) REFERENCES usuario (id),
    CONSTRAINT ck_historial_personal_entidad CHECK (entidad IN ('TURNO', 'ASISTENCIA')),
    INDEX ix_historial_personal_entidad (entidad, entidad_id),
    INDEX ix_historial_personal_empleado (empleado_id, ocurrido_en)
) ENGINE = InnoDB DEFAULT CHARSET = utf8mb4 COLLATE = utf8mb4_0900_ai_ci;

-- Sin triggers: con el registro binario activo, crearlos exige un privilegio
-- que el usuario de la aplicación no tiene. La aplicación nunca modifica ni
-- borra filas de historial_personal (solo inserta).

-- ---------------------------------------------------------------------
-- Permisos
-- ---------------------------------------------------------------------
INSERT INTO permiso (codigo, modulo, nombre, descripcion, orden) VALUES
('jornada.propia',     'personal', 'Mi jornada',                     'Ver mis turnos, registrar mi entrada, salida y descansos, y hacer solicitudes.', 1610),
('turnos.gestionar',   'personal', 'Planificar turnos',              'Armar la planificación semanal de las sucursales asignadas.', 1620),
('asistencia.revisar', 'personal', 'Revisar asistencia',             'Revisar entradas y salidas, registrar incidencias y resolver solicitudes.', 1630),
('personal.costos',    'personal', 'Ver costos de personal',         'Costo por hora de cada empleado y costo laboral estimado.', 1640);

-- Todos los roles de empleados registran su propia jornada.
INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.tipo_cuenta = 'EMPLEADO' AND r.codigo IN ('MOZO', 'CAJERO', 'BARISTA', 'COCINERO', 'ENCARGADO', 'GERENTE', 'ADMIN', 'SUPERADMIN')
  AND p.codigo = 'jornada.propia';

-- El encargado organiza los turnos y revisa la asistencia de su sucursal.
INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo IN ('ENCARGADO', 'GERENTE', 'ADMIN', 'SUPERADMIN') AND p.codigo IN ('turnos.gestionar', 'asistencia.revisar');

-- Costos: gerencia y administración.
INSERT INTO rol_permiso (rol_id, permiso_id, asignado_en)
SELECT r.id, p.id, UTC_TIMESTAMP(3) FROM rol r JOIN permiso p
WHERE r.codigo IN ('GERENTE', 'ADMIN', 'SUPERADMIN') AND p.codigo = 'personal.costos';

-- ---------------------------------------------------------------------
-- Parámetros (solo advertencias; revisar con el convenio que corresponda)
-- ---------------------------------------------------------------------
INSERT INTO configuracion (clave, valor, tipo, descripcion, actualizado_en) VALUES
('personal.tolerancia_tarde_minutos',  '5',  'ENTERO', 'Minutos después del inicio del turno a partir de los que la entrada cuenta como tardanza.', UTC_TIMESTAMP(3)),
('personal.descanso_entre_turnos_horas','12','ENTERO', 'Horas mínimas entre el fin de un turno y el inicio del siguiente (advertencia).', UTC_TIMESTAMP(3)),
('personal.horas_maximas_dia',          '9', 'ENTERO', 'Horas por día a partir de las que se advierte (sin contar descansos).', UTC_TIMESTAMP(3)),
('personal.horas_maximas_semana',       '48','ENTERO', 'Horas por semana a partir de las que se advierte si el empleado no tiene horas previstas.', UTC_TIMESTAMP(3)),
('personal.descanso_minimo_minutos',    '30','ENTERO', 'Descanso que se sugiere en turnos de más de 6 horas (advertencia).', UTC_TIMESTAMP(3)),
('personal.entrada_anticipada_minutos', '60','ENTERO', 'Con cuánta anticipación al turno se puede registrar la entrada.', UTC_TIMESTAMP(3));

-- #####################################################################
-- V017__puestos_segun_roles
-- #####################################################################
-- =====================================================================
-- V017: los puestos siguen a los roles.
--
-- * Cada puesto puede estar asociado a un rol de empleado (rol_codigo):
--   así, al dar de alta a alguien o cambiarle los roles, recibe el puesto
--   que corresponde (se crea solo si todavía no existe).
-- * Los puestos de ejemplo de V016 toman el nombre del rol (Cajero,
--   Mozo, Cocinero…; "Salón" pasa a llamarse como el rol de los mozos).
-- * Los empleados que quedaron sin puesto (gerencia, administración o
--   roles propios) reciben el de su rol principal.
-- * Los puestos de ejemplo que nadie usa se borran (en una base con
--   empleados; en una base nueva quedan como punto de partida).
-- =====================================================================

ALTER TABLE puesto
    ADD COLUMN rol_codigo VARCHAR(40) NULL AFTER codigo,
    ADD CONSTRAINT uq_puesto_rol UNIQUE (rol_codigo);

UPDATE puesto SET rol_codigo = 'BARISTA'   WHERE codigo = 'BARISTA';
UPDATE puesto SET rol_codigo = 'CAJERO'    WHERE codigo = 'CAJA';
UPDATE puesto SET rol_codigo = 'MOZO'      WHERE codigo = 'SALON';
UPDATE puesto SET rol_codigo = 'COCINERO'  WHERE codigo = 'COCINA';
UPDATE puesto SET rol_codigo = 'ENCARGADO' WHERE codigo = 'ENCARGADO';

-- El nombre del puesto, igual al del rol (si ningún otro puesto ya se llama así).
UPDATE IGNORE puesto p JOIN rol r ON r.codigo = p.rol_codigo
SET p.nombre = r.nombre, p.actualizado_en = UTC_TIMESTAMP(3)
WHERE p.codigo IN ('BARISTA', 'CAJA', 'SALON', 'COCINA', 'ENCARGADO');

-- Un puesto por cada rol de empleado que tenga gente y todavía no tenga puesto.
INSERT IGNORE INTO puesto (codigo, rol_codigo, nombre, descripcion, color, critico, activo, creado_en, actualizado_en)
SELECT LEFT(r.codigo, 30), r.codigo, LEFT(r.nombre, 60), r.descripcion,
       ELT(1 + (r.id MOD 6), '#8E6C88', '#6D9DC5', '#E5989B', '#B08968', '#6B705C', '#84A59D'),
       0, 1, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3)
FROM rol r
WHERE r.tipo_cuenta = 'EMPLEADO'
  AND NOT EXISTS (SELECT 1 FROM puesto p WHERE p.rol_codigo = r.codigo)
  AND EXISTS (SELECT 1 FROM usuario_rol ur JOIN empleado e ON e.usuario_id = ur.usuario_id WHERE ur.rol_id = r.id);

-- Empleados sin puesto: el de su rol principal (el de mayor jerarquía).
UPDATE empleado e
SET e.puesto_id = (
    SELECT p.id
    FROM usuario_rol ur
    JOIN rol r ON r.id = ur.rol_id
    JOIN puesto p ON p.rol_codigo = r.codigo
    WHERE ur.usuario_id = e.usuario_id
    ORDER BY FIELD(r.codigo, 'SUPERADMIN', 'ADMIN', 'GERENTE', 'ENCARGADO', 'BARISTA', 'CAJERO', 'MOZO', 'COCINERO') = 0,
             FIELD(r.codigo, 'SUPERADMIN', 'ADMIN', 'GERENTE', 'ENCARGADO', 'BARISTA', 'CAJERO', 'MOZO', 'COCINERO'), r.id
    LIMIT 1)
WHERE e.puesto_id IS NULL;

-- Puestos de ejemplo que nadie usa (solo en bases que ya tienen empleados).
DELETE c FROM cobertura_puesto c
JOIN puesto p ON p.id = c.puesto_id
WHERE p.codigo IN ('BARISTA', 'CAJA', 'SALON', 'COCINA', 'ENCARGADO')
  AND EXISTS (SELECT 1 FROM empleado)
  AND NOT EXISTS (SELECT 1 FROM empleado e WHERE e.puesto_id = p.id)
  AND NOT EXISTS (SELECT 1 FROM turno_trabajo t WHERE t.puesto_id = p.id);

DELETE p FROM puesto p
WHERE p.codigo IN ('BARISTA', 'CAJA', 'SALON', 'COCINA', 'ENCARGADO')
  AND EXISTS (SELECT 1 FROM empleado)
  AND NOT EXISTS (SELECT 1 FROM empleado e WHERE e.puesto_id = p.id)
  AND NOT EXISTS (SELECT 1 FROM turno_trabajo t WHERE t.puesto_id = p.id)
  AND NOT EXISTS (SELECT 1 FROM cobertura_puesto c WHERE c.puesto_id = p.id);

-- #####################################################################
-- Usuario administrador inicial
--   Email:      admin@bonbun.local
--   Contraseña: Admin2026  (temporal: el sistema pide cambiarla al entrar)
-- La contraseña se guarda con SHA1, igual que en el apunte de clase.
-- #####################################################################
INSERT INTO usuario (email, email_normalizado, password_hash, nombre, apellido, telefono, tipo_cuenta, activo,
                     debe_cambiar_password, intentos_fallidos, sello_seguridad, creado_en, actualizado_en)
VALUES ('admin@bonbun.local', 'admin@bonbun.local', SHA1('Admin2026'), 'Administrador', 'Bon&Bun', NULL, 'EMPLEADO', 1,
        1, 0, REPLACE(UUID(), '-', ''), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));
SET @admin = LAST_INSERT_ID();
INSERT INTO empleado (usuario_id, legajo, estado_laboral, creado_en, actualizado_en)
VALUES (@admin, CONCAT('BB-', LPAD(@admin, 5, '0')), 'ACTIVO', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3));
SET @empleado = LAST_INSERT_ID();
INSERT INTO empleado_sucursal (empleado_id, sucursal_id, es_principal, asignado_en)
SELECT @empleado, id, 1, UTC_TIMESTAMP(3) FROM sucursal WHERE activa = 1 ORDER BY id LIMIT 1;
INSERT INTO usuario_rol (usuario_id, rol_id, asignado_en)
SELECT @admin, id, UTC_TIMESTAMP(3) FROM rol WHERE codigo = 'SUPERADMIN';
