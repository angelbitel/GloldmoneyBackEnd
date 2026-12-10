/*
  Roles de usuario en la base, para gestionarlos desde Configuración → Usuarios del front.
  Idempotente: se puede ejecutar más de una vez.

  - ROLES: catálogo de roles. "codigo" es el nombre que usan las políticas del backend
    (Admin, Manager, Analyst); "nombre" es el que se muestra en pantalla.
  - USUARIOS.id_rol: rol del usuario (FK a ROLES), el mismo en todas sus filas de módulo.
    NULL = automático, como antes de esta tabla: usuario_admin = 1 da Gerente y el resto Consulta.
  - Al crear la columna, cada usuario queda con el rol que ya tenía al iniciar sesión
    ("Soporte" era Admin por Auth:RolesUsuarios del appsettings).

  El backend funciona sin este script (usa la regla automática); la pantalla de Usuarios avisa
  que falta aplicarlo.

  Ejecutar en UTF-8 para que no se dañen los acentos:
    sqlcmd -S <servidor> -d <base> ... -f 65001 -b -i deploy/sql/roles_usuarios.sql
*/
SET XACT_ABORT ON;
GO

IF OBJECT_ID(N'dbo.ROLES', N'U') IS NULL
BEGIN
    CREATE TABLE dbo.ROLES (
        id_rol      int          NOT NULL CONSTRAINT PK_ROLES PRIMARY KEY,
        codigo      varchar(20)  NOT NULL CONSTRAINT UQ_ROLES_codigo UNIQUE,
        nombre      varchar(40)  NOT NULL,
        descripcion varchar(200) NULL
    );
END;
GO

MERGE dbo.ROLES AS destino
USING (VALUES
    (1, 'Admin',   N'Administrador', N'Todo, incluida la administración: usuarios, empresas, grupos, valor del oro, parámetros y catálogos.'),
    (2, 'Manager', N'Gerente',       N'Empeños, abonos, retiros, cobros y clientes. No administra usuarios ni catálogos.'),
    (3, 'Analyst', N'Consulta',      N'Solo consulta: historial, consultas diarias, vencidos, inventario y Cuadros de Mando.')
) AS origen (id_rol, codigo, nombre, descripcion)
    ON destino.id_rol = origen.id_rol
WHEN NOT MATCHED THEN
    INSERT (id_rol, codigo, nombre, descripcion)
    VALUES (origen.id_rol, origen.codigo, origen.nombre, origen.descripcion);
GO

IF COL_LENGTH(N'dbo.USUARIOS', N'id_rol') IS NULL
BEGIN
    BEGIN TRANSACTION;

    ALTER TABLE dbo.USUARIOS ADD id_rol int NULL
        CONSTRAINT FK_USUARIOS_ROLES REFERENCES dbo.ROLES (id_rol);

    -- SQL dinámico: la columna es nueva en este mismo lote. El rol es por usuario (igual en
    -- todos sus módulos), con la misma regla del login: Gerente si alguna fila activa tiene
    -- usuario_admin = 1.
    EXEC (N'
        UPDATE U SET id_rol = CASE WHEN EXISTS (
                SELECT 1 FROM dbo.USUARIOS A
                WHERE A.nombre_usuario = U.nombre_usuario
                  AND A.usuario_admin = 1 AND ISNULL(A.status_cuenta, 0) = 0) THEN 2 ELSE 3 END
        FROM dbo.USUARIOS U;
        UPDATE dbo.USUARIOS SET id_rol = 1 WHERE nombre_usuario = ''Soporte'';');

    COMMIT TRANSACTION;
END;
GO
