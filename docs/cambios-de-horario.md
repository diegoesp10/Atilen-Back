# Cambios de horario

Un partido que aún no ha empezado (o aplazado) puede pedir otra fecha y hora: `MatchReschedule` (Domain/Reschedules)
guarda la solicitud con su conversación (`RescheduleEntry`: propuestas con su fecha, mensajes, decisiones y lo que pasa
solo), y un partido tiene como mucho una abierta (en negociación o con acuerdo sin aplicar; índice único filtrado
`IX_MatchReschedules_MatchId_Open`, 409 `reschedule.already_open` si dos la abren a la vez). Hablan en nombre de su equipo
la cuenta del club que lo gestiona y los técnicos vigentes de su plantilla, con la licencia del club vigente
(`RescheduleAccess`; nunca los jugadores, y el administrador solo lee); para abrirla, el otro equipo tiene que tener
también club con licencia en la app (`reschedule.other_team_unavailable`).

- **Negociación**: la última propuesta es la que vale y la tiene que aceptar el otro equipo (`reschedule.own_proposal`;
  si ha llegado otra mientras la miraba, 409 `reschedule.proposal_changed`). El que la pidió la retira y el otro la
  rechaza (`end`). Cada línea avisa con un `Alert` `MatchReschedule` (que sale también como notificación push,
  categoría «Cambios de horario»): las propuestas y los mensajes, al otro equipo; lo demás, a los dos menos a quien lo
  hizo; cada aviso nuevo resuelve el anterior de esa solicitud. Los mensajes se moderan como los comentarios.
- **Acuerdo**: al aceptar, si la federación de la liga tiene correo (ver *Federaciones*) y hay envío de correo, se
  encola después de guardar el acuerdo para la federación
  (`RescheduleEmails.Agreement`: el partido, la fecha que tenía, la acordada y quién la propuso y la aceptó, con
  `Reply-To` a los correos de las cuentas de los dos clubes) y una copia para cada club; nunca los mensajes. Sin correo,
  `send` lo manda después (409 `reschedule.federation_unavailable` si sigue sin poder) o un club apunta que lo ha
  presentado a mano (`presented`; el frontal saca el PDF). Hasta que la federación lo aplique, cualquiera de los dos lo
  puede anular.
- **La fecha del partido no se toca**: manda el calendario de la liga. `MatchReschedule.Refresh` pasa la solicitud a
  `Applied` cuando el partido tiene la hora acordada (±1 min) y a `Expired` si empieza, se juega o se cancela, si llega
  la hora que tenía sin acuerdo o si pasan 3 horas de la acordada sin publicarse. Lo hacen el trabajo
  `match-reschedules` (cada 30 min, y también cuando `real-data` trae partidos cambiados) y cada acción antes de
  aplicarse; al leer, `StatusFor` lo calcula sin guardar (las consultas no escriben).
- Concurrencia: `MatchReschedules` lleva `rowversion` (dos personas contestando a la vez: la segunda recibe 409 y
  recarga).

## Federaciones

La **Federación Nacional** (RFEF) y la de **cada comunidad autónoma** (`Domain/Federations/Community`: las diecisiete y
Ceuta y Melilla, que tienen la suya), lista fija que no se crea ni se borra. `FederationContact` guarda el correo y «A la
atención de» de cada una (`Community` a `null` = la nacional; índice único sin filtro, así la nacional tampoco se repite;
tabla de cada entorno, no de la base real). Lo pone el administrador (pestaña «Federación»). `Communities.Find` reconoce
la comunidad por su nombre o el de cualquiera de sus provincias, en castellano o en la lengua de la comunidad, con o sin
«Provincia de», «Principado de»… («Araba/Álava», «A Coruña», «Illes Balears»).

- **La comunidad de un equipo** (`FederationDirectory.CommunityOfTeamAsync`): la que ha elegido su club en Configuración
  (`Club.Community`); si no, la provincia de su ficha de la federación (`TeamProfile.Province`); si no, su liga (dónde se
  juega, `Competition.Region`: la 3.ª RFEF · Grupo 2 es asturiana, o la comunidad que la organiza); si no, **Asturias**.
  Cada equipo ve las dos suyas, la nacional y la de su comunidad (en el cambio de horario y, el club, en Configuración).
- **Adonde va el acuerdo** (`ForMatchAsync`): a la nacional si la liga es del ámbito nacional; si es autonómica, a la de
  la comunidad de su ámbito (`Territory.Name`) o, si no lo dice, a la de `Competition.Region` y, si tampoco, a la del
  equipo de casa. Sin correo en esa federación, los clubes descargan el PDF y lo presentan ellos.
- La migración `FederationsByCommunity` pasó los correos que había por ámbito a su sitio: el del ámbito nacional a la
  nacional y el de cada ámbito autonómico a su comunidad por el nombre (uno que no sea de ninguna se quita).
