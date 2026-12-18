(function () {
  "use strict";

  var oculto = "oculto";
  var enlaces = Array.prototype.slice.call(document.querySelectorAll(".menu-item"));
  var titulo = document.querySelector("h1");
  var bajada = document.querySelector(".bajada");

  var vistas = {
    inicio:    { titulo: "Management", bajada: "Todo lo que importa de Ryses, en una sola pantalla.", tarjetas: null },
    agenda:    { titulo: "Agenda", bajada: "Tu cronograma de sesiones y proyectos.", tarjetas: [".cronograma"] },
    proyectos: { titulo: "Proyectos", bajada: "Estado y avance de tus proyectos activos.", tarjetas: [".cronograma", ".grid--arriba > .tarjeta--clara:not(.vista-previa)"] },
    archivos:  { titulo: "Archivos", bajada: "Todo lo que guardaste, a mano.", tarjetas: [".archivos", ".vista-previa"] },
    video:     { titulo: "Video y audio", bajada: "Calidad, modos y buffer de tu transmisión.", tarjetas: [".grid--arriba > .tarjeta--clara:not(.vista-previa)", ".vista-previa"] },
    mapeador:  { titulo: "Mapeador", bajada: "Controles, perfiles y equipo en juego.", tarjetas: [".cronograma", ".equipo"] },
    ajustes:   { titulo: "Ajustes", bajada: "Preferencias de Ryses para este equipo.", tarjetas: [".equipo"] }
  };

  var todas = Array.prototype.slice.call(document.querySelectorAll(".grid > .tarjeta"));

  function mostrar(panel) {
    var vista = vistas[panel];
    if (!vista) return;
    todas.forEach(function (tarjeta) { tarjeta.classList.remove(oculto); });

    if (vista.tarjetas) {
      var permitidas = [];
      vista.tarjetas.forEach(function (selector) {
        document.querySelectorAll(selector).forEach(function (el) { permitidas.push(el); });
      });
      todas.forEach(function (tarjeta) {
        if (permitidas.indexOf(tarjeta) === -1) tarjeta.classList.add(oculto);
      });
    }

    if (titulo) titulo.textContent = vista.titulo;
    if (bajada) bajada.textContent = vista.bajada;
    enlaces.forEach(function (enlace) {
      var activo = enlace.dataset.panel === panel;
      enlace.classList.toggle("activo", activo);
      if (activo) enlace.setAttribute("aria-current", "page");
      else enlace.removeAttribute("aria-current");
    });
  }

  enlaces.forEach(function (enlace) {
    enlace.addEventListener("click", function () { mostrar(enlace.dataset.panel); });
  });

  var periodos = Array.prototype.slice.call(document.querySelectorAll(".periodo-btn"));
  periodos.forEach(function (boton) {
    boton.addEventListener("click", function () {
      periodos.forEach(function (otro) {
        var activo = otro === boton;
        otro.classList.toggle("activo", activo);
        otro.setAttribute("aria-pressed", activo ? "true" : "false");
      });
    });
  });

  var buscar = document.getElementById("buscar");
  if (buscar) {
    buscar.addEventListener("input", function () {
      var texto = buscar.value.trim().toLowerCase();
      document.querySelectorAll(".lista-archivos li").forEach(function (fila) {
        fila.classList.toggle(oculto, texto !== "" && fila.textContent.toLowerCase().indexOf(texto) === -1);
      });
    });
  }

  document.querySelector(".fecha button").addEventListener("click", function () {
    var fecha = document.querySelector(".fecha span");
    if (!fecha) return;
    var partes = fecha.textContent.trim().split(" ");
    var meses = ["JANUARY","FEBRUARY","MARCH","APRIL","MAY","JUNE","JULY","AUGUST","SEPTEMBER","OCTOBER","NOVEMBER","DECEMBER"];
    var indice = meses.indexOf(partes[0]);
    var dia = Number(partes[1].replace(",", "")) + 1;
    if (dia > 30) { dia = 1; indice = (indice + 1) % meses.length; }
    fecha.textContent = meses[indice] + " " + String(dia).padStart(2, "0") + ", 2023";
  });
})();
