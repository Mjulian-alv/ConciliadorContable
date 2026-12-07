# Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - Los estados comparten estructura para comparar las acciones disponibles en cada ficha.
from html import escape
from pathlib import Path
import re

SOURCE = Path(__file__).resolve().parent
ROOT = SOURCE.parents[3]
CSS = """
.sidebar .brand{margin-bottom:12px}
.sidebar nav{gap:2px}
.sidebar nav a{padding:6px 10px;font-size:12px;gap:7px}
.sidebar .nav-caption{padding:13px 10px 5px}
.sidebar-foot{padding:12px 4px}
.workspace{display:grid;grid-template-columns:minmax(0,1.47fr) minmax(0,1fr);gap:18px;align-items:start}
.workspace .panel{padding:19px}
.workspace .table-wrap td,.workspace .table-wrap th{padding:11px 8px}
.workspace .table-wrap td:nth-child(3){overflow-wrap:anywhere}
.filter{display:flex;gap:12px;align-items:flex-end;margin:13px 0 16px;flex-wrap:wrap}
.filter>label:first-child{flex:1;min-width:155px}
.filter .check{min-height:39px}
.checklist{display:grid;grid-template-columns:1fr 1fr;gap:15px 10px;margin:12px 0 0}
.checklist h3{font-size:13px;margin-bottom:5px}
.checklist label{font-size:12px;margin:3px 0}
.divider{margin:17px 0;padding-top:15px;border-top:1px solid var(--line)}
.end{display:flex;justify-content:flex-end;gap:8px;flex-wrap:wrap}
.field-note{font-size:12px;margin:0 0 12px}
.empty{padding:34px 12px;text-align:center;color:var(--muted)}
.pending{max-width:660px}
.modal{width:590px;max-height:none}
.modal .checklist{grid-template-columns:repeat(3,1fr)}
.modal .grid2{margin:12px 0}
.scope{color:var(--muted);margin:0 0 16px}
input[readonly],input:disabled,select:disabled{background:#f0f4f6!important}
"""
GROUPS = (
    ("ARCA Cliente", ("ArcaOffline", "ArcaPerfiles", "ArcaEquivalencias", "ArcaPyR")),
    ("Agrupador de Conceptos", ("AgrProcesador", "AgrHomologaciones", "AgrConciliacion", "AgrConciliacionInterna", "AgrCuentasContables", "AgrClaveMaestra")),
    ("Asientos para el estudio", ("AsientosGenerar", "AsientosConfig")),
)
PEOPLE = (
    ("Luciana Ferreyra", "lferreyra", "", "Admin", True, ()),
    ("Martín Sosa", "msosa", "", "Usuario", True, ("AgrProcesador", "AgrHomologaciones", "AsientosGenerar")),
    ("Camila Benítez", "cbenitez", "camila.benitez@alvearsupermercados.com.ar", "Usuario", True, ()),
    ("Mariano Acosta", "macosta", "mariano.acosta@alvearsupermercados.com.ar", "Usuario", True, ("ArcaOffline", "ArcaPyR")),
    ("Paula Ibarra", "pibarra", "", "Usuario", False, ("AgrConciliacion",)),
)
NAV = (
    ("ARCA CLIENTE", ("⇄|Comprobantes", "▤|Perfiles de comprobantes", "⇄|Percepciones y retenciones", "▤|Perfiles PyR")),
    ("AGRUPADOR DE CONCEPTOS", ("▦|Procesador de movimientos", "≡|Gestión de homologaciones", "⌕|Consulta de movimientos", "⇄|Conciliación externa", "↔|Conciliación interna", "#|Cuentas contables")),
    ("ASIENTOS PARA EL ESTUDIO", ("⇪|Generar asientos", "☰|Historial de generaciones", "⚙|Configuración")),
    ("ADMINISTRACIÓN", ("▤|Usuarios",)),
)


def button(title, primary=False, disabled=False):
    return f'<button type="button"{" class=primary" if primary else ""}{" disabled" if disabled else ""}>{title}</button>'


def field(title, value="", error="", attributes="", kind="text"):
    message = f'<span class="ferr">{error}</span>' if error else ""
    return f'<label>{title}<input type="{kind}" value="{escape(value)}" {"class=err aria-invalid=true" if error else ""} {attributes}>{message}</label>'


def role(value, disabled=False, error=False, apphub=False):
    if apphub:
        return '<label>Rol<input value="Usuario" readonly><small>El rol se cambia en AppHub.</small></label>'
    choices = "".join(f'<option{" selected" if value == item else ""}>{item}</option>' for item in ("Usuario", "Admin"))
    message = '<span class="ferr">El sistema tiene que conservar al menos un Admin activo.</span>' if error else ""
    return f'<label>Rol<select {"class=err aria-invalid=true" if error else ""} {"disabled" if disabled else ""}>{choices}</select>{message}</label>'


def check(title, checked=False, disabled=False):
    return f'<label class="check"><input type="checkbox" {"checked" if checked else ""} {"disabled" if disabled else ""}>{title}</label>'


def catalog(selected, admin=False, readonly=False):
    note = '<div class="notice">El rol Admin tiene todos los permisos. Se conservan los permisos asignados.</div>' if admin else ""
    groups = "".join(f'<div><h3>{module}</h3>{"".join(check(p, p in selected) for p in permissions)}</div>' for module, permissions in GROUPS)
    return f'<div class="divider"><h3>Permisos por módulo</h3>{note}<fieldset class="checklist" {"disabled" if admin or readonly else ""}>{groups}</fieldset></div>'


def heading(title, controls=""):
    return f'<div class="page-heading"><div><p class="eyebrow">ADMINISTRACIÓN</p><h1>{title}</h1></div><div class="end">{controls}</div></div>'


def table(columns, rows):
    headers = "".join(f"<th>{name}</th>" for name in columns)
    body = "".join(f'<tr class="{style}">' + "".join(f"<td>{cell}</td>" for cell in row) + "</tr>" for style, row in rows)
    return f'<div class="table-wrap"><table><thead><tr>{headers}</tr></thead><tbody>{body}</tbody></table></div>'


def users(selected=1, empty=False):
    rows = []
    for i, (name, username, email, access, active, permissions) in enumerate(PEOPLE):
        if empty:
            break
        pending = bool(email and not permissions)
        badge = '<small><span class="badge warn">Acceso pendiente</span></small>' if pending else ""
        status = '<span class="badge ok">Activo</span>' if active else '<span class="badge neutral">Inactivo</span>'
        count = len(permissions) if access != "Admin" else "12 · todos"
        rows.append(("sel" if i == selected else "pend" if pending else "", (name + badge, username, email or "—", access, status, count)))
    grid = table(("Nombre", "Usuario", "Correo", "Rol", "Estado", "Permisos"), rows)
    filter_box = '<div class="filter">' + field("Buscar por nombre, usuario o correo", "navarro" if empty else "", attributes='placeholder="Buscá un usuario"') + check("Sólo los que no tienen permisos", empty) + '</div>'
    blank = '<div class="empty">No hay usuarios que coincidan con el filtro.</div>' if empty else ""
    return f'<section class="panel"><h2>Listado de usuarios</h2>{filter_box}{grid}{blank}</section>'


def ficha(index, readonly=False, error=False):
    name, username, email, access, active, permissions = PEOPLE[index]
    admin = access == "Admin"
    warning = '<div class="notice">Es el último Admin activo. No podés bajarle el rol ni desactivarlo. Esta ficha corresponde a tu usuario.</div>' if admin else ""
    password = '<p class="muted field-note">Este usuario ingresa por AppHub.</p>' if email else button("Blanquear contraseña", disabled=readonly)
    controls = f'<div class="divider end">{password}{button("Guardar cambios", True, readonly)}</div>'
    return (f'<section class="panel"><h2>{name}</h2><p class="muted field-note">{username}{" · " + email if email else ""}</p>'
            + warning + '<div class="grid2">'
            + field("Nombre visible", "" if error else name, "Ingresá un nombre." if error else "", "readonly" if readonly else "")
            + role("Usuario" if error else access, (admin and not error) or readonly, error, bool(email)) + '</div>'
            + check("Activo", active, admin or readonly) + catalog(permissions, admin if not error else False, readonly or error) + controls + '</section>')


def listing(index=1, empty=False, readonly=False, error=False):
    controls = '<a class="button" href="05-historial.html">Ver historial</a>' + button("Nuevo usuario", True, readonly)
    note = '<div class="notice error" role="alert"><strong>La base de usuarios está en modo de sólo lectura.</strong> Se puede consultar el listado, pero no guardar cambios, crear usuarios ni blanquear contraseñas.</div>' if readonly else ""
    detail = ficha(index, readonly, error) if not empty else ""
    return heading("Usuarios", controls) + note + f'<div class="{"workspace" if not empty else ""}">{users(index, empty)}{detail}</div>'


def dialog(title, body, submit):
    return (f'<div class="backdrop"><section class="modal" role="dialog" aria-label="{title}"><h2>{title}</h2>'
            + body + f'<div class="foot">{button("Cancelar")}{button(submit, True)}</div></section></div>')


def password_fields(error="", mismatch=False, short=False):
    # El valor enmascarado es un marcador visual, sin una contraseña de ejemplo en el HTML.
    first = field("Contraseña nueva", "•••••" if short else "••••••••••", error if short else "")
    second = field("Repetí la contraseña", "•••••••••" if mismatch else "•••••" if short else "••••••••••", error if mismatch else "")
    return f'<div class="grid2">{first}{second}</div>'


def new_user(error=False):
    account = field("Usuario", "msosa" if error else "vrojas", "Ese usuario ya existe." if error else "")
    body = '<div class="grid2">' + field("Nombre visible", "Valentina Rojas") + account + '</div>'
    body += '<p class="muted field-note">Usuario de 3 a 32 caracteres: letras, números, punto, guion y guion bajo.</p>'
    body += password_fields("Usá al menos 8 caracteres." if error else "", short=error)
    body += '<small>Mínimo 8 caracteres. La cuenta se crea activa.</small><div class="grid2">' + role("Usuario") + '</div>'
    return dialog("Nuevo usuario local", body + catalog(("ArcaOffline", "AsientosGenerar")), "Crear usuario")


def reset_password(error=False):
    body = '<p class="muted">Martín Sosa · msosa · usuario local</p>'
    body += password_fields("Las dos contraseñas no coinciden." if error else "", mismatch=error)
    return dialog("Blanquear contraseña", body + "<small>Mínimo 8 caracteres.</small>", "Guardar contraseña")


def history(empty=False):
    rows = (
        ("07/12/2026 10:48", "AppHub", "lfarias", "RolAppHub", "Admin → Usuario"),
        ("07/12/2026 10:34", "lferreyra", "msosa", "Contrasena", "Contraseña actualizada"),
        ("07/12/2026 10:20", "lferreyra", "pibarra", "Activo", "Activo → Inactivo"),
        ("07/12/2026 09:56", "lferreyra", "msosa", "Permisos", "AgrProcesador, AgrHomologaciones → AgrProcesador, AgrHomologaciones, AsientosGenerar"),
        ("07/12/2026 09:56", "lferreyra", "msosa", "Nombre", "Martín A. Sosa → Martín Sosa"),
        ("07/12/2026 09:15", "lferreyra", "msosa", "Alta", "Usuario local creado · Usuario · Activo"),
    )
    grid = table(("Fecha (Argentina)", "Quién", "Destino", "Acción", "Detalle"), [] if empty else [("", row) for row in rows])
    blank = '<div class="empty">Todavía no hay cambios registrados.</div>' if empty else ""
    return (heading("Historial de cambios", '<a class="button" href="01-usuarios.html">Volver a Usuarios</a>')
            + '<section class="panel"><p class="scope">El historial incluye cambios hechos en la web y sincronizaciones de rol de AppHub. Los cambios del escritorio quedan fuera del historial.</p>'
            + grid + blank + '</section>')


def page(title, body, overlay="", pending=False):
    groups = (("INICIO", ("⌂|Inicio",)),) + (() if pending else NAV)
    nav = ""
    for group, links in groups:
        nav += f'<div class="nav-caption">{group}</div><nav>'
        for item in links:
            icon, label = item.split("|")
            active = label == ("Inicio" if pending else "Usuarios")
            nav += f'<a href="#" {"class=active" if active else ""}><span>{icon}</span>{label}</a>'
        nav += '</nav>'
    signed_in = "Camila Benítez" if pending else "Luciana Ferreyra"
    company = 'Alvear Supermercados' + (' · sesión de AppHub' if pending else '')
    logout = '' if pending else '<a href="#">Cerrar sesión ↗</a>'
    version = re.search(r"<Version>(.*?)</Version>", (ROOT / "Directory.Build.props").read_text(encoding="utf-8")).group(1)
    return f"""<!doctype html>
<!-- Fecha: 07/12/2026 - TAREA: 00263 - Linea: 1 - La maqueta usa el marco y los componentes visuales de Conciliador.Web. -->
<html lang="es-AR"><head><meta charset="utf-8"><title>{title}</title>
<link rel="stylesheet" href="../../../../Conciliador.Web/wwwroot/app.css"><style>{CSS}</style></head>
<body><div class="app-shell"><aside class="sidebar"><a href="#" class="brand"><span class="brand-mark">C</span><span>Conciliador<small>CONTABLE</small></span></a>
{nav}<div class="sidebar-foot"><span class="status-dot"></span>{signed_in}<small>{company}</small>{logout}</div></aside>
<div class="main-shell"><header class="topbar"><span>Conciliador Contable <span class="muted"> / {title}</span></span><span class="pill">ENTORNO CONFIGURADO</span></header>
<main class="content">{body}</main><footer>Conciliador Contable · ARCA Cliente · Agrupador de Conceptos · v{version}</footer></div></div>
{overlay}</body></html>
"""


def main():
    pages = {
        "01-usuarios": page("Usuarios", listing()),
        "01-usuarios-vacio": page("Usuarios", listing(empty=True)),
        "01-usuarios-error": page("Usuarios", listing(readonly=True)),
        "02-ficha-admin": page("Usuarios", listing(0)),
        "02-ficha-error": page("Usuarios", listing(0, error=True)),
        "02-ficha-microsoft": page("Usuarios", listing(2)),
        "03-nuevo": page("Usuarios", listing(), new_user()),
        "03-nuevo-error": page("Usuarios", listing(), new_user(True)),
        "04-contrasena": page("Usuarios", listing(), reset_password()),
        "04-contrasena-error": page("Usuarios", listing(), reset_password(True)),
        "05-historial": page("Usuarios / Historial", history()),
        "05-historial-vacio": page("Usuarios / Historial", history(True)),
        "06-acceso-pendiente": page("Inicio", '<section class="panel pending"><h1>Acceso pendiente</h1><p>Tu acceso al Conciliador está pendiente: un administrador tiene que asignarte los permisos.</p><a class="button primary" href="#">Volver al menú de AppHub ↗</a></section>', pending=True),
    }
    for name, document in pages.items():
        (SOURCE / f"{name}.html").write_text(document, encoding="utf-8")


if __name__ == "__main__":
    main()
