const chatForm = document.getElementById('chat-form');
const chatLog = document.getElementById('chat-log');
const chatText = document.getElementById('chat-text');
const chatStatus = document.getElementById('chat-status');
const chatSend = document.getElementById('chat-send');
const chatTime = new Intl.DateTimeFormat('ru-BY', {
  timeZone: 'Europe/Minsk', day: 'numeric', month: 'short', hour: '2-digit', minute: '2-digit'
});
let bookingChat = null;

function closeBookingChat() {
  if (!bookingChat) return;
  clearTimeout(bookingChat.timer);
  bookingChat.request?.abort();
  bookingChat = null;
  chatLog.replaceChildren();
  chatText.value = '';
  chatText.removeAttribute('aria-invalid');
  chatSend.disabled = chatText.readOnly = false;
  chatForm.hidden = true;
}

function openBookingChat(bookingId, name) {
  if (!session) return;
  closeBookingChat();
  showScreen('chat');
  document.getElementById('chat-title').focus();
  document.getElementById('chat-partner').textContent = name;
  const path = '/api/bookings/' + bookingId + '/chat';
  const chat = { bookingId, name, path, token: session.accessToken, messageIds: [], sending: false };
  bookingChat = chat;
  chatForm.action = path;
  chatStatus.textContent = 'Загружаем сообщения…';
  return refreshBookingChat(chat);
}

async function refreshBookingChat(chat) {
  clearTimeout(chat.timer);
  chat.request?.abort();
  const request = new AbortController();
  chat.request = request;
  try {
    const data = await apiRequest(chat.path, { token: chat.token, signal: request.signal });
    if (bookingChat !== chat || request.signal.aborted) return;
    renderChatMessages(chat, data.messages);
    chatForm.hidden = false;
    if (!chat.sending && !chat.sendFailed)
      chatStatus.textContent = data.messages.length ? '' : 'Здесь можно обсудить детали записи.';
  } catch (error) {
    if (bookingChat !== chat || request.signal.aborted) return;
    if (error.status === 401) {
      logout();
      showError('Сессия завершилась. Войдите снова.');
      return;
    }
    if (error.status === 404) {
      chatForm.hidden = true;
      chatStatus.textContent = 'Чат доступен участникам после подтверждения записи.';
      return;
    }
    if (!chat.sending && !chat.sendFailed) chatStatus.textContent = 'Не удалось обновить сообщения. Повторяем…';
  }
  if (bookingChat === chat && !request.signal.aborted)
    chat.timer = setTimeout(() => refreshBookingChat(chat), 3000);
}

function renderChatMessages(chat, messages) {
  const previous = chat.messageIds;
  const appendOnly = messages.length >= previous.length &&
    previous.every((id, index) => messages[index].id === id);
  if (appendOnly && messages.length === previous.length) return;
  const atBottom = !previous.length || chatLog.scrollHeight - chatLog.scrollTop - chatLog.clientHeight < 60;
  const nodes = messages.slice(appendOnly ? previous.length : 0).map(message => {
    const bubble = catalogElement('div', message.isMine ? 'chat-bubble mine' : 'chat-bubble');
    const sender = message.isMine ? 'Вы' : chat.name;
    bubble.append(catalogElement('p', 'chat-meta', sender + ' · ' + chatTime.format(new Date(message.createdAt))));
    bubble.append(catalogElement('p', 'chat-message', message.text ?? 'Вложение'));
    return bubble;
  });
  if (appendOnly)
    chatLog.append(...nodes);
  else
    chatLog.replaceChildren(...nodes);
  chat.messageIds = messages.map(message => message.id);
  if (atBottom) chatLog.scrollTop = chatLog.scrollHeight;
}

chatForm.addEventListener('submit', async event => {
  event.preventDefault();
  const chat = bookingChat;
  if (!chat || chat.sending) return;
  const text = chatText.value.trim();
  if (!text) {
    chatText.setAttribute('aria-invalid', 'true');
    chatStatus.textContent = 'Напишите сообщение.';
    chatText.focus();
    return;
  }
  chat.sending = true;
  chat.sendFailed = false;
  chatSend.disabled = chatText.readOnly = true;
  chatStatus.textContent = 'Отправляем…';
  try {
    await apiRequest(chat.path, { token: chat.token, body: { text } });
    if (bookingChat !== chat) return;
    chatText.value = '';
    chatStatus.textContent = 'Сообщение отправлено.';
    chatLog.scrollTop = chatLog.scrollHeight;
  } catch (error) {
    if (bookingChat !== chat) return;
    if (error.status === 401) {
      logout();
      showError('Сессия завершилась. Войдите снова.');
      return;
    }
    chat.sendFailed = true;
    chatStatus.textContent = error.message;
  } finally {
    if (bookingChat === chat) {
      chat.sending = false;
      chatSend.disabled = chatText.readOnly = false;
      chatText.focus();
    }
  }
  if (bookingChat === chat && !chat.sendFailed) await refreshBookingChat(chat);
});

chatText.addEventListener('input', () => {
  chatText.removeAttribute('aria-invalid');
  if (bookingChat) bookingChat.sendFailed = false;
  chatStatus.textContent = '';
});
document.getElementById('chat-back').addEventListener('click', () => showScreen('bookings', bookingChat?.bookingId));
