import '@angular/compiler';
import assert from 'node:assert/strict';
import test from 'node:test';
import { OrderListComponent } from '../dist/tests/components/order-list/order-list.component.js';

const auth = { currentUser: { id: 2, role: 'executor' } };

test('После принятия последнего заказа на второй странице видны пять оставшихся', async () => {
  const available = [1, 2, 3, 4, 5, 6].map(id => ({ id, status: 'new' }));
  const service = {
    async acceptOrder(id) {
      available.find(order => order.id === id).status = 'in_progress';
    },
    async getOrders(filter, page) {
      const rows = available.filter(order => order.status === filter);
      const start = (page - 1) * 5;
      return { items: rows.slice(start, start + 5), totalPages: Math.ceil(rows.length / 5) };
    }
  };

  const list = new OrderListComponent(auth, service, null);
  list.filter = 'new';
  list.page = 2;
  await list.loadOrders();
  assert.equal(list.orders.length, 1);
  await list.acceptOrder(6);

  assert.equal(list.page, 1);
  assert.equal(list.totalPages, 1);
  assert.deepEqual(list.orders.map(order => order.id), [1, 2, 3, 4, 5]);
  assert.equal(list.loading, false);
});

test('Запоздалый ответ не заменяет результаты нового фильтра', async () => {
  const slow = Promise.withResolvers();
  const service = {
    async getOrders(filter) {
      if (filter === 'new') return slow.promise;
      return { items: [{ id: 2, status: 'completed' }], totalPages: 1 };
    }
  };

  const list = new OrderListComponent(auth, service, null);
  list.filter = 'new';
  const first = list.loadOrders();
  list.filter = 'completed';
  await list.loadOrders();
  slow.resolve({ items: [{ id: 1, status: 'new' }], totalPages: 1 });
  await first;

  assert.deepEqual(list.orders, [{ id: 2, status: 'completed' }]);
});
