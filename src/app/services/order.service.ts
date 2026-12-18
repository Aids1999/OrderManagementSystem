import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { API_URL } from '../api.config';
import { Order, OrderForm, OrderStatus, PageResult } from '../models';

@Injectable({ providedIn: 'root' })
export class OrderService {
  constructor(private http: HttpClient) {}

  getOrders(
    status: OrderStatus | 'all',
    page: number,
    pageSize = 5
  ): Promise<PageResult<Order>> {
    const params = new HttpParams()
      .set('status', status)
      .set('page', page)
      .set('pageSize', pageSize);
    return firstValueFrom(this.http.get<PageResult<Order>>(`${API_URL}/orders`, { params }));
  }

  getOrder(id: number): Promise<Order> {
    return firstValueFrom(this.http.get<Order>(`${API_URL}/orders/${id}`));
  }

  createOrder(form: OrderForm): Promise<Order> {
    return firstValueFrom(this.http.post<Order>(`${API_URL}/orders`, form));
  }

  async updateOrder(id: number, form: OrderForm): Promise<void> {
    await firstValueFrom(this.http.put<void>(`${API_URL}/orders/${id}`, form));
  }

  async deleteOrder(id: number): Promise<void> {
    await firstValueFrom(this.http.delete<void>(`${API_URL}/orders/${id}`));
  }

  async acceptOrder(id: number): Promise<void> {
    await firstValueFrom(this.http.patch<void>(`${API_URL}/orders/${id}`, {
      status: 'in_progress'
    }));
  }

  async completeOrder(id: number): Promise<void> {
    await firstValueFrom(this.http.patch<void>(`${API_URL}/orders/${id}`, {
      status: 'completed'
    }));
  }
}
